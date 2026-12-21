using System.Data.Common;
using System.Reflection;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Persistence.Auditing;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Genesis.Api.Modules.Audit.Application;

/// <summary>
/// The audit trail is built from SaveChanges change tracking only. A write to an audited table that EF sends from
/// anywhere else (ExecuteUpdate, ExecuteDelete, ExecuteSql, FromSql) would leave no event, so it is refused before it
/// reaches the server. Raw Npgsql commands are outside EF; an architecture rule covers them in the source.
/// </summary>
internal static partial class AuditBypassGuard
{
    /// <summary>The tables of the <see cref="AuditedAttribute"/> entities; the category of an audited entity is its table.</summary>
    public static IReadOnlySet<string> AuditedTables { get; } = typeof(AuditedAttribute).Assembly.GetTypes()
        .Select(type => type.GetCustomAttribute<AuditedAttribute>()?.Category)
        .OfType<string>()
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Throws when <paramref name="command"/> writes an audited table and does not come from SaveChanges.</summary>
    public static void Check(DbCommand command, CommandEventData eventData)
    {
        if (eventData.CommandSource == CommandSource.SaveChanges)
        {
            return;
        }

        if (WrittenAuditedTable(command.CommandText) is { } table)
        {
            throw new NotSupportedException(
                $"Writes to the audited table '{table}' go through SaveChangesAsync so the audit event is written with them; "
                + $"{eventData.CommandSource} bypasses the audit trail.");
        }
    }

    /// <summary>The first audited table that <paramref name="sql"/> inserts into, updates, deletes from or truncates, if any.</summary>
    public static string? WrittenAuditedTable(string? sql)
    {
        if (string.IsNullOrEmpty(sql))
        {
            return null;
        }

        foreach (Match match in WriteTarget().Matches(sql))
        {
            var table = match.Groups["table"].Value;
            if (AuditedTables.Contains(table))
            {
                return table;
            }
        }

        return null;
    }

    [GeneratedRegex(
        @"\b(?:insert\s+into|update|delete\s+from|merge\s+into|truncate(?:\s+table)?)\s+(?:only\s+)?(?:""?genesis""?\s*\.\s*)?""?(?<table>[a-z_][a-z0-9_]*)""?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WriteTarget();
}
