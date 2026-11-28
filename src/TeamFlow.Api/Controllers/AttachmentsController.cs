using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Api.Security;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
[RequireWorkspace]
public sealed class AttachmentsController : ControllerBase
{
    private const long MaxFileSize = 10 * 1024 * 1024;
    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".pdf"] = "application/pdf",
        [".txt"] = "text/plain",
        [".csv"] = "text/csv",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".zip"] = "application/zip"
    };

    private readonly TeamFlowDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IFileStorage _storage;

    public AttachmentsController(TeamFlowDbContext db, ITenantContext tenant, IFileStorage storage)
    {
        _db = db;
        _tenant = tenant;
        _storage = storage;
    }

    [HttpPost("api/tasks/{taskId:guid}/attachments")]
    [RequestSizeLimit(MaxFileSize)]
    public async Task<ActionResult<AttachmentDto>> Upload(Guid taskId, IFormFile file, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var task = await _db.Tasks.SingleOrDefaultAsync(x => x.Id == taskId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Task was not found.");
        if (file.Length <= 0 || file.Length > MaxFileSize)
            throw new InvalidOperationException("Attachment must be between 1 byte and 10 MB.");
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.TryGetValue(extension, out var expectedContentType))
            throw new InvalidOperationException("Attachment type is not allowed.");
        if (!string.Equals(file.ContentType, expectedContentType, StringComparison.OrdinalIgnoreCase) && file.ContentType != "application/octet-stream")
            throw new InvalidOperationException("Attachment content type does not match its extension.");

        await using var input = file.OpenReadStream();
        await ValidateSignature(input, extension, cancellationToken);
        input.Position = 0;
        var stored = await _storage.SaveAsync(input, file.FileName, expectedContentType, cancellationToken);
        try
        {
            var attachment = new Attachment(workspaceId, task.Id, stored.BlobKey, stored.FileName, stored.Size, stored.ContentType);
            _db.Attachments.Add(attachment);
            _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "task.attachment_uploaded", nameof(TaskItem), task.Id));
            await _db.SaveChangesAsync(cancellationToken);
            return Ok(new AttachmentDto(attachment.Id, attachment.FileName, attachment.Size, attachment.ContentType, attachment.CreatedAt));
        }
        catch
        {
            await _storage.DeleteAsync(stored.BlobKey, cancellationToken);
            throw;
        }
    }

    [HttpGet("api/attachments/{attachmentId:guid}/download")]
    public async Task<IActionResult> Download(Guid attachmentId, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var attachment = await _db.Attachments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attachmentId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Attachment was not found.");
        var stream = await _storage.OpenReadAsync(attachment.BlobKey, cancellationToken);
        return File(stream, attachment.ContentType, attachment.FileName);
    }

    private static async Task ValidateSignature(Stream stream, string extension, CancellationToken cancellationToken)
    {
        if (extension is ".txt" or ".csv")
            return;
        var header = new byte[12];
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        var signature = header.AsSpan(0, read);
        var valid = extension switch
        {
            ".png" => signature.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".jpg" or ".jpeg" => signature.Length >= 3 && signature[0] == 0xFF && signature[1] == 0xD8 && signature[2] == 0xFF,
            ".gif" => signature.StartsWith("GIF87a"u8) || signature.StartsWith("GIF89a"u8),
            ".pdf" => signature.StartsWith("%PDF"u8),
            ".zip" or ".docx" or ".xlsx" => signature.StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }) || signature.StartsWith(new byte[] { 0x50, 0x4B, 0x05, 0x06 }),
            _ => false
        };
        if (!valid)
            throw new InvalidOperationException("Attachment signature does not match its file type.");
    }
}
