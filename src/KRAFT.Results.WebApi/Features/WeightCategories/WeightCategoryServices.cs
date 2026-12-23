namespace KRAFT.Results.WebApi.Features.WeightCategories;

internal static class WeightCategoryServices
{
    internal static IServiceCollection AddWeightCategories(this IServiceCollection services)
    {
        services.AddScoped<WeightCategoryResolver>();

        return services;
    }
}
