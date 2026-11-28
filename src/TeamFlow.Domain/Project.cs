using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Project : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public ProjectStatus Status { get; private set; } = ProjectStatus.Active;

    private Project()
    {
    }

    public Project(Guid workspaceId, string name, string description)
    {
        if (workspaceId == Guid.Empty)
            throw new DomainException("Workspace is required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Project name is required.");

        WorkspaceId = workspaceId;
        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
    }

    public void Update(string name, string description)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Project name is required.");
        Name = name.Trim();
        Description = description?.Trim() ?? string.Empty;
    }

    public void Archive() => Status = ProjectStatus.Archived;
    public void Restore() => Status = ProjectStatus.Active;
}
