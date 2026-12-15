using Volo.Abp.Modularity;

namespace Mes;

[DependsOn(
    typeof(MesApplicationModule),
    typeof(MesDomainTestModule)
)]
public class MesApplicationTestModule : AbpModule
{

}
