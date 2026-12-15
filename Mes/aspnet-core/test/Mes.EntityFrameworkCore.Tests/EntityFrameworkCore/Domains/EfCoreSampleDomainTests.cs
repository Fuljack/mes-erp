using Mes.Samples;
using Xunit;

namespace Mes.EntityFrameworkCore.Domains;

[Collection(MesTestConsts.CollectionDefinitionName)]
public class EfCoreSampleDomainTests : SampleDomainTests<MesEntityFrameworkCoreTestModule>
{

}
