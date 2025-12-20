using Dal.Interfaces;
using Dal.Dapper;
using Dal.Data;
using Entity.Models.Seckill;
using System;
using System.Collections.Generic;
using System.Text;

namespace Dal
{
    public class SeckillVoucherDapperManager : BaseDapperRepository<SeckillVoucher>, ISeckillVoucherDapperManager
    {
        public SeckillVoucherDapperManager(SqliteConnectionData connection) : base(connection)
        {

        }
    }
}
