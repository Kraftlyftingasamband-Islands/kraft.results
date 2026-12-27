using KRAFT.Results.Contracts;

namespace KRAFT.Results.Web.Client.Features.Platforms;

internal static class PreparationMessages
{
    internal const string SaveFailed = "Ekki tókst að vista. Reyndu aftur.";

    // Publishing the schedule answers with its own messages; RegistrationOpen means something else there.
    internal const string GroupWithoutTimeCode = ErrorCodes.PreparationGroupWithoutTime;

    internal static string ForPublishCode(string? code) => code switch
    {
        ErrorCodes.PreparationRegistrationOpen => "Dagskráin er birt þegar skráningu lýkur.",
        GroupWithoutTimeCode => "Öll holl með keppendum þurfa tíma áður en dagskráin er birt.",
        _ => ForCode(code),
    };

    internal static string ForCode(string? code) => code switch
    {
        ErrorCodes.PreparationRegistrationOpen => "Skráning er enn opin.",
        ErrorCodes.PreparationLotsLocked => "Ekki er hægt að draga aftur eftir að keppandi hefur verið vigtaður eða lyfta skráð.",
        ErrorCodes.PreparationLotNumberTaken => "Annar keppandi á mótinu hefur þetta rásnúmer.",
        ErrorCodes.PreparationLotNumberMustBePositive => "Rásnúmer verður að vera 1 eða hærra.",
        ErrorCodes.PreparationGroupNotEmpty => "Aðeins er hægt að fjarlægja tómt holl.",
        ErrorCodes.PreparationPlatformNotEmpty => "Aðeins er hægt að fjarlægja pall án holla.",
        ErrorCodes.PreparationInternationalMeet => "Alþjóðleg mót eru ekki undirbúin hér.",
        ErrorCodes.PreparationChanged => "Einhver annar breytti undirbúningnum á sama tíma. Reyndu aftur.",
        _ => SaveFailed,
    };
}
