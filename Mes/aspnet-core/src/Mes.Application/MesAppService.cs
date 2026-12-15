using System;
using System.Collections.Generic;
using System.Text;
using Mes.Localization;
using Volo.Abp.Application.Services;

namespace Mes;

/* Inherit your application services from this class.
 */
public abstract class MesAppService : ApplicationService
{
    protected MesAppService()
    {
        LocalizationResource = typeof(MesResource);
    }
}
