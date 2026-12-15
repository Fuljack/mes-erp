using System.Threading.Tasks;

namespace Mes.Data;

public interface IMesDbSchemaMigrator
{
    Task MigrateAsync();
}
