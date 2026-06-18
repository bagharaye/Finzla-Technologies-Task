using System.Data;

namespace TransactionIngestion.Api.Persistence;

public interface IDbConnectionFactory
{
    IDbConnection CreateConnection();
}
