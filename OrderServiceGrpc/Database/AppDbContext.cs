using Confluent.Kafka;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using OrderServiceGrpc.Helpers;
using OrderServiceGrpc.Models.ConfigModels;
using OrderServiceGrpc.Models.Entities;
using System.Data;
using System.Data.Common;
using System.Reflection.Emit;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;

namespace OrderServiceGrpc.Database
{
    public interface IDBContext // for repos
    {
        Task<(IDbConnection? Connection, IDbTransaction? DbTransaction, bool ownConnection)> GetConnectionAsync();
    }

    public interface IDbContextTransactionManager // for orchestrators
    {
        Task BeginTransactionAsync();
        Task CommitTransactionAsync();
        Task RollbackTransactionAsync();
    }

    public class AppDbContext : DbContext, IDBContext, IDbContextTransactionManager
    {
        #region EF Core DBsets
        public DbSet<OrderOutbox> OrderOutbox { get; set; }
        public DbSet<OutboxStatus> OutboxStatus { get; set; }
        public DbSet<Inventory> Inventory { get; set; }
        public DbSet<CartStatus> CartStatuses { get; set; }
        public DbSet<CartItemStatus> CartItemStatuses { get; set; }
        public DbSet<Cart> Carts { get; set; }
        public DbSet<CartItem> CartItems { get; set; }
        #endregion

        private readonly ILogger<AppDbContext> _logger;
        private readonly IOptions<DatabaseConfig> _dbConfig;
        private readonly IOptions<DatabaseConnection> _connectionStrings;
        private string _selectedConnectionString { get; set; }

        private IDbConnection? Connection { get; set; }
        private IDbTransaction? DbTransaction { get; set; }

        public AppDbContext(DbContextOptions<AppDbContext> options, IOptions<DatabaseConfig> dbConfig, 
            IOptions<DatabaseConnection> connectionStrings, ILogger<AppDbContext> logger) : base(options) 
        {
            _logger = logger;
            _dbConfig = dbConfig;
            _connectionStrings = connectionStrings;
            Connection = null; DbTransaction = null;
        }

        public async Task<(IDbConnection? Connection, IDbTransaction? DbTransaction, bool ownConnection)> GetConnectionAsync()
        {
            DbConnection conn = Database.GetDbConnection();
            if(conn.State == ConnectionState.Closed)
            {
                await conn.OpenAsync();
            }

            DbTransaction? transaction = Database.CurrentTransaction?.GetDbTransaction();
            
            return (conn, transaction, transaction != null? false : true);
        }

        public async Task BeginTransactionAsync()
        {
            IDbContextTransaction? trx = Database.CurrentTransaction;

            if (trx is not null)
            {
                throw new InvalidOperationException("A transaction is already active.");
            }

            _logger.LogInformation("Transaction Started!");
            await Database.BeginTransactionAsync();
        }

        public async Task CommitTransactionAsync()
        {
            IDbContextTransaction? trx = Database.CurrentTransaction;
            if(trx == null)
            {
                _logger.LogError("No transaction found");
                return;
            }

            try
            {
                _logger.LogInformation("Comitted transaction");
            }
            catch(Exception e)
            {
                _logger.LogError(e, "Failed to commit transaction");
                throw;
            }
            finally
            {
                await trx.DisposeAsync();
            }
        }

        public async Task RollbackTransactionAsync()
        {
            var tx = Database.CurrentTransaction;
            if (tx is null) return;

            _logger.LogWarning("UnitOfWork — rolling back transaction");
            try
            {
                await tx.RollbackAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "UnitOfWork — rollback failed");
                throw;
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }


        private string GetDbConnectionString()
        {
            _selectedConnectionString = (_dbConfig.Value.Database.ToLower(), _dbConfig.Value.Mode.ToLower()) switch
            {
                ("home", "local") => _connectionStrings.Value.SqlServerHomeConnection,
                ("home", "docker") => _connectionStrings.Value.SqlServerHomeDockerConnection,
                ("work", "local") => _connectionStrings.Value.SqlServerWorkConnection,
                ("work", "docker") => _connectionStrings.Value.SqlServerWorkDockerConnection,
                _ => ""
            };

            return _selectedConnectionString;
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Payload JSON check constraint — mirrors the SQL schema
            modelBuilder.Entity<OrderOutbox>()
                .ToTable(tb => tb.HasCheckConstraint("CK_OrderOutbox_Payload_JSON", "ISJSON(Payload) > 0"));

            // Headers default
            modelBuilder.Entity<OrderOutbox>()
                .Property(o => o.Headers)
                .HasDefaultValue("{}");

            // Seed OutboxStatus
            modelBuilder.Entity<OutboxStatus>().HasData(
                new OutboxStatus { StatusId = 1, StatusName = "PENDING" },
                new OutboxStatus { StatusId = 2, StatusName = "PROCESSING" },
                new OutboxStatus { StatusId = 3, StatusName = "PUBLISHED" },
                new OutboxStatus { StatusId = 4, StatusName = "FAILED" }
            );

            // Partial index equivalent — EF Core filtered index
            modelBuilder.Entity<OrderOutbox>()
                .HasIndex(o => new { o.StatusId, o.ScheduledAt })
                .HasFilter("StatusId IN (1, 4)")
                .HasDatabaseName("idx_OrderOutbox_Status_Scheduled");

            modelBuilder.Entity<OrderOutbox>()
                .HasIndex(o => new { o.AggregateId, o.AggregateType })
                .HasDatabaseName("idx_OrderOutbox_Aggregate");

            // CART & CART ITEMS
            modelBuilder.Entity<CartStatus>(e =>
            {
                e.HasIndex(x => x.CartStatusName).IsUnique();
            });

            modelBuilder.Entity<CartItemStatus>(e =>
            {
                e.HasIndex(x => x.CartItemStatusName).IsUnique();
            });

            modelBuilder.Entity<Cart>(e =>
            {
                e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
                e.Property(x => x.IsDeleted).HasDefaultValue(false);

                e.HasOne(x => x.Status)
                    .WithMany(s => s.Carts)
                    .HasForeignKey(x => x.StatusId)
                    .OnDelete(DeleteBehavior.Restrict);

                e.HasIndex(x => x.UserId);
                e.HasQueryFilter(x => !x.IsDeleted); // soft delete
            });

            modelBuilder.Entity<CartItem>(e =>
            {
                e.Property(x => x.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
                e.Property(x => x.IsDeleted).HasDefaultValue(false);

                e.HasOne(x => x.Cart)
                    .WithMany(c => c.Items)
                    .HasForeignKey(x => x.CartId)
                    .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(x => x.Status)
                    .WithMany(s => s.CartItems)
                    .HasForeignKey(x => x.StatusId)
                    .OnDelete(DeleteBehavior.Restrict);

                e.HasIndex(x => x.CartId);
                e.HasIndex(x => x.ProductId);
                e.HasQueryFilter(x => !x.IsDeleted); // soft delete
            });
        }
    }
}
