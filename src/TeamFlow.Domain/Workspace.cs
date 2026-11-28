using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Workspace : Entity
{
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;

    private Workspace()
    {
    }

    public Workspace(string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Workspace name is required.");
        if (string.IsNullOrWhiteSpace(slug))
            throw new DomainException("Workspace slug is required.");

        Name = name.Trim();
        Slug = slug.Trim().ToLowerInvariant();
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Workspace name is required.");
        Name = name.Trim();
    }
}
