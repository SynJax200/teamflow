using TeamFlow.Domain;

namespace TeamFlow.Contracts;

public sealed record ExportJobDto(Guid Id, ExportStatus Status, DateTime CreatedAt, DateTime? CompletedAt, string? Error);
public sealed record CreateExportRequest(Guid ProjectId);
