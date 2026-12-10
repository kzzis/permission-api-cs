// shortcut: in-memory sample rules, replace with a DB query (employeeId -> resources) before production.
public class PermissionRules
{
    private static readonly Dictionary<string, string[]> Rules = new()
    {
        ["E0001"] = ["sales-report", "hr-data"],
        ["E0002"] = ["sales-report"],
    };

    public bool CanView(string employeeId, string resource) =>
        Rules.TryGetValue(employeeId, out var list) && list.Contains(resource);
}
