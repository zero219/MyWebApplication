using Dal.Interfaces;
using Dal.Data;
using Entity.Models.Seckill;
using System;
using System.Collections.Generic;
using System.Text;

namespace Dal
{
    public class VoucherOrderManager : BaseRepository<VoucherOrder>, IVoucherOrderManager
    {
        public VoucherOrderManager(RoutineDbContext context) : base(context)
        {
        }
    }
}
