using Mes.Localization;
using Volo.Abp.AspNetCore.Mvc;

namespace Mes.Controllers;

/* Inherit your controllers from this class.
 */
public abstract class MesController : AbpControllerBase
{
    protected MesController()
    {
        LocalizationResource = typeof(MesResource);
    }
}
