using Volo.Abp.Modularity;

namespace Mes;

[DependsOn(
    typeof(MesDomainModule),
    typeof(MesTestBaseModule)
)]
public class MesDomainTestModule : AbpModule
{

}
