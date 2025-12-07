using Entity.Models.Seckill;
using Bll.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;
using Dal.Interfaces;

namespace Bll
{
    public class VoucherService : BaseService<Voucher>, IVoucherService
    {
        private readonly IVoucherManager _voucherManager;
        public VoucherService(IVoucherManager voucherManager) : base(voucherManager)
        {
            _voucherManager = voucherManager;
        }
    }
}
