namespace KRAFT.Results.Web.Client.Features.Records;

/// <param name="Era">The era slug, or null for the current era.</param>
/// <param name="Lift">The phone tab the board opens on, or null for the default tab.</param>
public sealed record class RecordBoardAddress(string Gender, string AgeCategory, string EquipmentType, string? Era, string? Lift = null)
{
    public string Href
    {
        get
        {
            string href = WithQuery($"/records/{Escape(Gender)}/{Escape(AgeCategory)}");
            return Lift is null ? href : $"{href}&lift={Escape(Lift)}";
        }
    }

    public string StandardsHref => WithQuery($"/records/{Escape(Gender)}/{Escape(AgeCategory)}/standards");

    public string RecordHref(string weightClass, string lift) =>
        WithQuery($"/records/{Escape(Gender)}/{Escape(AgeCategory)}/{Escape(weightClass)}/{Escape(lift)}");

    private static string Escape(string value) => Uri.EscapeDataString(value);

    private string WithQuery(string path) => Era is null
        ? $"{path}?equipmentType={Escape(EquipmentType)}"
        : $"{path}?equipmentType={Escape(EquipmentType)}&era={Escape(Era)}";
}
