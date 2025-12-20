using Dal.Interfaces;
using Dal.Data;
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
