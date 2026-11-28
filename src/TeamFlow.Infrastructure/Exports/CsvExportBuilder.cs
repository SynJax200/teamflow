using System.Globalization;
using System.Text;
using TeamFlow.Domain;

namespace TeamFlow.Infrastructure.Exports;

internal static class CsvExportBuilder
{
    public static string Build(IReadOnlyList<TaskItem> tasks)
    {
        var builder = new StringBuilder();
        builder.AppendLine("TaskId,ProjectId,Title,Description,Status,Priority,AssigneeId,Position,UpdatedAt");
        foreach (var task in tasks)
        {
            builder.AppendLine(string.Join(',',
                task.Id,
                task.ProjectId,
                Escape(task.Title),
                Escape(task.Description),
                task.Status,
                task.Priority,
                task.AssigneeId,
                task.Position.ToString(CultureInfo.InvariantCulture),
                task.UpdatedAt.ToString("O", CultureInfo.InvariantCulture)));
        }
        return builder.ToString();
    }

    internal static string Escape(string value)
    {
        var significant = value.TrimStart();
        if (significant.Length > 0 && significant[0] is '=' or '+' or '-' or '@')
            value = "'" + value;
        return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
