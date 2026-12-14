using System.Reflection;

namespace KRAFT.Results.WebApi.UnitTests.Helpers;

internal static class ParticipationTestHelper
{
    internal static void SetProperty<T>(object target, string propertyName, T value)
    {
        PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        property.SetValue(target, value);
    }
}
