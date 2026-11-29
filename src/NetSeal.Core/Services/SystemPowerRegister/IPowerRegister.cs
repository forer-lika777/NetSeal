using NetSeal.Core.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace NetSeal.Core.Services.SystemPowerRegister;

public interface IPowerRegister
{
    public event EventHandler<PowerMode>? PowerModeChanged;

    public void Register();

    public void UnRegister();
}
