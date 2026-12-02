using System.Text;

namespace AppTemplate.Application.Core.Common.Redaction;

public static class RedactedMembers
{
    public const string Mark = "[redacted]";

    public static bool Print(StringBuilder builder, params ReadOnlySpan<(string Name, object? Value)> members)
    {
        ArgumentNullException.ThrowIfNull(builder);

        for (int index = 0; index < members.Length; index++)
        {
            builder.Append(index == 0 ? "" : ", ").Append(members[index].Name).Append(" = ").Append(members[index].Value);
        }

        return true;
    }
}
