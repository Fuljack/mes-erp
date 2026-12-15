using Xunit;

namespace Mes.EntityFrameworkCore;

[CollectionDefinition(MesTestConsts.CollectionDefinitionName)]
public class MesEntityFrameworkCoreCollection : ICollectionFixture<MesEntityFrameworkCoreFixture>
{

}
