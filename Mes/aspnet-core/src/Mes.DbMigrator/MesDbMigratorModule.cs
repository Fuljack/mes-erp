using Mes.EntityFrameworkCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Mes.DbMigrator;

[DependsOn(
    typeof(AbpAutofacModule),
    typeof(MesEntityFrameworkCoreModule),
    typeof(MesApplicationContractsModule)
    )]
public class MesDbMigratorModule : AbpModule
{
}
