using KRAFT.Results.WebApi.Features.Records.ComputeRecords;
using KRAFT.Results.WebApi.Features.Records.Get;
using KRAFT.Results.WebApi.Features.Records.GetHistory;

namespace KRAFT.Results.WebApi.Features.Records;

internal static class RecordServices
{
    internal static IServiceCollection AddRecords(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddScoped<GetRecordsHandler>();
        services.AddScoped<GetRecordHistoryHandler>();
        services.AddScoped<RecordReferenceDataCache>();
        services.AddScoped<RecordSlotResolver>();
        services.AddScoped<RecordComputationService>();
        services.AddSingleton<RecordComputationChannel>();
        services.AddHostedService<RecordComputationWorker>();

        return services;
    }
}
