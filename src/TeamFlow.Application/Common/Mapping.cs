using TeamFlow.Application.Abstractions;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.Application.Common;

public static class Mapping
{
    public static TaskDto ToTaskDto(TaskItem task, UserSummary? assignee = null) => new(
        task.Id,
        task.Title,
        task.Description,
        task.Status,
        task.Priority,
        task.AssigneeId,
        assignee?.DisplayName,
        task.Position,
        task.UpdatedAt,
        task.RowVersion);

    public static BoardDto ToBoardDto(Project project, IReadOnlyList<TaskItem> tasks, IReadOnlyDictionary<Guid, UserSummary> users)
    {
        var projectDto = new ProjectDto(project.Id, project.Name, project.Description, project.Status, project.CreatedAt, tasks.Count);
        var columns = Enum.GetValues<TaskStatus>()
            .OrderBy(x => x)
            .Select(status => new BoardColumnDto(status, tasks
                .Where(x => x.Status == status)
                .OrderBy(x => x.Position)
                .Select(x => ToTaskDto(x, x.AssigneeId.HasValue && users.TryGetValue(x.AssigneeId.Value, out var user) ? user : null))
                .ToList()))
            .ToList();
        return new BoardDto(projectDto, columns);
    }
}
