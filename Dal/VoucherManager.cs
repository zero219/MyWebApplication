using Dal.Interfaces;
using Dal.Data;
using Entity.Models.Seckill;
using System;
using System.Collections.Generic;
using System.Text;

namespace Dal
{
    public class VoucherManager : BaseRepository<Voucher>, IVoucherManager
    {
        public VoucherManager(RoutineDbContext context) : base(context)
        {

        }
    }
}
