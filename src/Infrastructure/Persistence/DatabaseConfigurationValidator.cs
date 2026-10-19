using Microsoft.Extensions.Configuration;

namespace HQSCare.Infrastructure.Persistence;

public static class DatabaseConfigurationValidator
{
    public static string ValidateDefaultConnection(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string is missing. Configure 'ConnectionStrings:DefaultConnection'.");
        }

        return connectionString;
    }
}
