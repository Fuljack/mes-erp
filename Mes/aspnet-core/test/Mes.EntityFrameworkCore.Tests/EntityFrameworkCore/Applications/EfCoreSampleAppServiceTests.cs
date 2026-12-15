using Mes.Samples;
using Xunit;

namespace Mes.EntityFrameworkCore.Applications;

[Collection(MesTestConsts.CollectionDefinitionName)]
public class EfCoreSampleAppServiceTests : SampleAppServiceTests<MesEntityFrameworkCoreTestModule>
{

}
