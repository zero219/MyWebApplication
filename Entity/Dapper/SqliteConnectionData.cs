using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Entity.Dapper
{
    public class SqliteConnectionData
    {
        private readonly string _connectionString;

        public SqliteConnectionData(string connectionString)
        {
            _connectionString = connectionString ?? throw new Exception("Sqlite connection string is null");
        }
        public IDbConnection CreateConnection()
        {
            return new SqliteConnection(_connectionString);
        }
    }
}
