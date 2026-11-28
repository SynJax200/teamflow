namespace TeamFlow.Application.Common;

public sealed class ForbiddenException(string message) : Exception(message);
