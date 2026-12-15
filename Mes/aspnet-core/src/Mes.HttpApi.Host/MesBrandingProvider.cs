using Microsoft.Extensions.Localization;
using Mes.Localization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Ui.Branding;

namespace Mes;

[Dependency(ReplaceServices = true)]
public class MesBrandingProvider : DefaultBrandingProvider
{
    private IStringLocalizer<MesResource> _localizer;

    public MesBrandingProvider(IStringLocalizer<MesResource> localizer)
    {
        _localizer = localizer;
    }

    public override string AppName => _localizer["AppName"];
}
