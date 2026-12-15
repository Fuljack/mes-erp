using Volo.Abp.Modularity;

namespace Mes;

public abstract class MesApplicationTestBase<TStartupModule> : MesTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{

}
