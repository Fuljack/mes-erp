using Volo.Abp.Modularity;

namespace Mes;

/* Inherit from this class for your domain layer tests. */
public abstract class MesDomainTestBase<TStartupModule> : MesTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{

}
