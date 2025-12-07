using Entity.Models.Seckill;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace IBll
{
    public interface ISeckillVoucherDapperService
    {
        Task<SeckillVoucher> GetSeckillVoucherAsync(int id);
    }
}
