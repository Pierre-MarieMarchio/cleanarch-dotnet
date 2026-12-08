using System.Text;

namespace AppTemplate.Application.Core.Common.Redaction;

public static class RedactedMembers
{
    public const string Mark = "[redacted]";

    public static string Describe(string type, params ReadOnlySpan<(string Name, object? Value)> members)
    {
        ArgumentNullException.ThrowIfNull(type);

        var description = new StringBuilder(type).Append(" {");

        for (int index = 0; index < members.Length; index++)
        {
            description.Append(index == 0 ? " " : ", ").Append(members[index].Name).Append(" = ").Append(members[index].Value);
        }

        return description.Append(" }").ToString();
    }
}
