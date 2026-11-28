using TeamFlow.Domain;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.Contracts;

public sealed record ProjectDto(Guid Id, string Name, string Description, ProjectStatus Status, DateTime CreatedAt, int TaskCount);
public sealed record CreateProjectRequest(string Name, string Description);
public sealed record UpdateProjectRequest(string Name, string Description);
public sealed record BoardDto(ProjectDto Project, IReadOnlyList<BoardColumnDto> Columns);
public sealed record BoardColumnDto(TaskStatus Status, IReadOnlyList<TaskDto> Tasks);
