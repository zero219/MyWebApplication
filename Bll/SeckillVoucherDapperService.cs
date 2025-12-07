using Bll.Interfaces;
using Dal.Interfaces;
using Entity.Models.Seckill;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Bll
{
    public class SeckillVoucherDapperService : ISeckillVoucherDapperService
    {
        private readonly ISeckillVoucherDapperManager  _seckillVoucherDapperManager;
        public SeckillVoucherDapperService(ISeckillVoucherDapperManager seckillVoucherDapperManager)
        {
            _seckillVoucherDapperManager = seckillVoucherDapperManager;
        }

        public async Task<SeckillVoucher> GetSeckillVoucherAsync(int id)
        {
            return await _seckillVoucherDapperManager.GetOneAsync(id);
        }
    }
}
