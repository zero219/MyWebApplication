
using Dal.Interfaces;
using Dapper;
using Entity.Dapper;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Dal
{
    public class BaseDapperRepository<T> : IBaseDapperRepository<T>, IDisposable where T : class
    {
        private readonly SqliteConnectionData _connectionData;
        private readonly string _tableName;
        private bool _disposed;
        public BaseDapperRepository(SqliteConnectionData connectionData)
        {
            this._connectionData = connectionData ?? throw new ArgumentException(nameof(connectionData));
            var tableAttr = typeof(T).GetCustomAttribute<TableAttribute>();
            _tableName = tableAttr?.Name ?? typeof(T).Name;
        }
        protected IDbConnection CreateConnection() => _connectionData.CreateConnection();

        #region CRUD

        public async Task<T> GetOneAsync(int id)
        {
            using var conn = CreateConnection();
            var parameters = new DynamicParameters();
            var sql = new StringBuilder();
            sql.Append($"SELECT * FROM {_tableName} WHERE 1=1");
            sql.Append(" AND Id = @Id");
            parameters.Add("@Id", id);
            return await conn.QueryFirstOrDefaultAsync<T>(sql.ToString(), new { Id = id }) ?? null;
        }

        public async Task<IEnumerable<T>> GetAllAsync()
        {
            using var conn = CreateConnection();
            var sql = $"SELECT * FROM {_tableName}";
            return await conn.QueryAsync<T>(sql);
        }

        public async Task<int> InsertAsync(T entity)
        {
            using var conn = CreateConnection();

            var props = typeof(T).GetProperties()
                                 .Where(p => p.Name != "Id")
                                 .ToArray();

            var columns = string.Join(",", props.Select(p => p.Name));
            var values = string.Join(",", props.Select(p => $"@{p.Name}"));

            var sql = $@"
                        INSERT INTO {_tableName} ({columns}) 
                        VALUES ({values});
                        SELECT last_insert_rowid();";

            return await conn.ExecuteScalarAsync<int>(sql, entity);
        }

        public async Task<bool> UpdateAsync(T entity)
        {
            using var conn = CreateConnection();

            var props = typeof(T).GetProperties()
                                 .Where(p => p.Name != "Id")
                                 .ToArray();

            var setClause = string.Join(",", props.Select(p => $"{p.Name}=@{p.Name}"));
            var sql = $@"UPDATE {_tableName} SET {setClause} WHERE Id=@Id";

            var rows = await conn.ExecuteAsync(sql, entity);
            return rows > 0;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            using var conn = CreateConnection();
            var sql = $"DELETE FROM {_tableName} WHERE Id = @Id";
            var rows = await conn.ExecuteAsync(sql, new { Id = id });
            return rows > 0;
        }

        #endregion

        #region 释放资源

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                // 当前无可释放资源
                // 但未来如果加上缓存、事务、DbTransaction、DbConnection 等，可以放进来

                _disposed = true;
            }
        }

        ~BaseDapperRepository()
        {
            Dispose(false);
        }
        #endregion
    }
}
