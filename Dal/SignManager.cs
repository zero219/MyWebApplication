using Dal.Interfaces;
using Dal.Data;
using Entity.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Dal
{
    internal class SignManager : BaseRepository<Sign>, ISignManager
    {
        public SignManager(RoutineDbContext context) : base(context)
        {
        }
    }
}
