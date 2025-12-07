using Dal.Interfaces;
using Entity.Data;
using Entity.Models.Seckill;

namespace Dal
{
    public class SeckillVoucherManager : BaseRepository<SeckillVoucher>, ISeckillVoucherManager
    {
        public SeckillVoucherManager(RoutineDbContext context) : base(context)
        {

        }
    }
}
