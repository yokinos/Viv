using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Contracts.Abstractions
{
    public interface IVivBusinessException
    {
        int Code { get; }
    }
}
