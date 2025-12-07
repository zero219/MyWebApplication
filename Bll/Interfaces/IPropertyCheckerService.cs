using System;
using System.Collections.Generic;
using System.Text;

namespace Bll.Interfaces
{
    public interface IPropertyCheckerService
    {
        bool TypeHasProperties<T>(string fields);
    }
}
