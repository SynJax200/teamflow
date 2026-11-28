namespace TeamFlow.Contracts;

public sealed record CreateCommentRequest(string Body);
public sealed record CommentDto(Guid Id, string Body, Guid AuthorId, string AuthorName, DateTime CreatedAt);
public sealed record AttachmentDto(Guid Id, string FileName, long Size, string ContentType, DateTime CreatedAt);
public sealed record ActivityDto(Guid Id, string Action, string EntityType, Guid EntityId, string ActorName, DateTime Timestamp, string? MetadataJson);
public sealed record NotificationDto(Guid Id, string Type, string Message, string? Link, DateTime CreatedAt, DateTime? ReadAt);
