using CivicLink.Domain;
using CivicLink.Infrastructure.Persistence;
using CivicLink.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CivicLink.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCivicLinkInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CivicLinkDbContext>(o =>
            o.UseSqlServer(connectionString, s => s.UseNetTopologySuite()));
        services.AddScoped<IIncidentRepository, IncidentRepository>();
        return services;
    }
}
