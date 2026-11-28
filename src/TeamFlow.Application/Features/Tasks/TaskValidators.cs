using FluentValidation;
using TeamFlow.Domain;

namespace TeamFlow.Application.Features.Tasks;

public sealed class CreateTaskCommandValidator : AbstractValidator<CreateTaskCommand>
{
    public CreateTaskCommandValidator()
    {
        RuleFor(x => x.ProjectId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(8000);
        RuleFor(x => x.Priority).Must(x => Enum.IsDefined(x));
        RuleFor(x => x.AssigneeId).Must(x => x is null || x != Guid.Empty);
    }
}

public sealed class UpdateTaskCommandValidator : AbstractValidator<UpdateTaskCommand>
{
    public UpdateTaskCommandValidator()
    {
        RuleFor(x => x.TaskId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(8000);
        RuleFor(x => x.Priority).Must(x => Enum.IsDefined(x));
        RuleFor(x => x.AssigneeId).Must(x => x is null || x != Guid.Empty);
    }
}

public sealed class MoveTaskCommandValidator : AbstractValidator<MoveTaskCommand>
{
    public MoveTaskCommandValidator()
    {
        RuleFor(x => x.TaskId).NotEmpty();
        RuleFor(x => x.Status).Must(x => Enum.IsDefined(x));
        RuleFor(x => x.Position).GreaterThanOrEqualTo(0);
    }
}

public sealed class GetTaskDetailsQueryValidator : AbstractValidator<GetTaskDetailsQuery>
{
    public GetTaskDetailsQueryValidator() => RuleFor(x => x.TaskId).NotEmpty();
}

public sealed class AddCommentCommandValidator : AbstractValidator<AddCommentCommand>
{
    public AddCommentCommandValidator()
    {
        RuleFor(x => x.TaskId).NotEmpty();
        RuleFor(x => x.Body).NotEmpty().MaximumLength(4000);
    }
}
