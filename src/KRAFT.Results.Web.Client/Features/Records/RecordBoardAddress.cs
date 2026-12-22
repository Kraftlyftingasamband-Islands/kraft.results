namespace KRAFT.Results.Web.Client.Features.Records;

/// <param name="Era">The era slug, or null for the current era.</param>
public sealed record class RecordBoardAddress(string Gender, string AgeCategory, string EquipmentType, string? Era)
{
    public string Href => WithQuery($"/records/{Escape(Gender)}/{Escape(AgeCategory)}");

    public string RecordHref(string weightClass, string lift) =>
        WithQuery($"/records/{Escape(Gender)}/{Escape(AgeCategory)}/{Escape(weightClass)}/{Escape(lift)}");

    private static string Escape(string value) => Uri.EscapeDataString(value);

    private string WithQuery(string path) => Era is null
        ? $"{path}?equipmentType={Escape(EquipmentType)}"
        : $"{path}?equipmentType={Escape(EquipmentType)}&era={Escape(Era)}";
}
