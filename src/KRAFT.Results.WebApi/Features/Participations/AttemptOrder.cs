namespace KRAFT.Results.WebApi.Features.Participations;

// Confirmed lets an attempt break the order rule: only the operator screen passes it, for a weight the table confirmed
// against the IPF rules, or to restore a value on undo (DOMAIN.md § Rule warnings).
internal enum AttemptOrder
{
    Checked,
    Confirmed,
}
