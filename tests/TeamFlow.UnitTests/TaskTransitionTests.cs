using FluentAssertions;
using TeamFlow.Domain;
using TeamFlow.Domain.Exceptions;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.UnitTests;

public sealed class TaskTransitionTests
{
    [Theory]
    [InlineData(TaskStatus.Todo, TaskStatus.InProgress)]
    [InlineData(TaskStatus.InProgress, TaskStatus.Todo)]
    [InlineData(TaskStatus.InProgress, TaskStatus.Review)]
    [InlineData(TaskStatus.Review, TaskStatus.InProgress)]
    [InlineData(TaskStatus.Review, TaskStatus.Done)]
    [InlineData(TaskStatus.Done, TaskStatus.Review)]
    public void Allowed_transition_succeeds_and_rotates_row_version(TaskStatus from, TaskStatus to)
    {
        var task = CreateTask();
        SetStatus(task, from);
        var version = task.RowVersion;

        task.MoveTo(to);

        task.Status.Should().Be(to);
        task.RowVersion.Should().NotBe(version);
    }

    [Theory]
    [InlineData(TaskStatus.Todo, TaskStatus.Review)]
    [InlineData(TaskStatus.Todo, TaskStatus.Done)]
    [InlineData(TaskStatus.InProgress, TaskStatus.Done)]
    [InlineData(TaskStatus.Done, TaskStatus.Todo)]
    [InlineData(TaskStatus.Done, TaskStatus.InProgress)]
    public void Invalid_transition_is_rejected_without_mutation(TaskStatus from, TaskStatus to)
    {
        var task = CreateTask();
        SetStatus(task, from);
        var version = task.RowVersion;

        var act = () => task.MoveTo(to);

        act.Should().Throw<DomainException>();
        task.Status.Should().Be(from);
        task.RowVersion.Should().Be(version);
    }

    [Fact]
    public void Details_and_position_updates_rotate_row_version()
    {
        var task = CreateTask();
        var version = task.RowVersion;

        task.UpdateDetails("Updated", "Description", TaskPriority.High, Guid.NewGuid());
        task.ChangePosition(2500);

        task.Title.Should().Be("Updated");
        task.Position.Should().Be(2500);
        task.RowVersion.Should().NotBe(version);
    }

    [Fact]
    public void Negative_position_is_rejected()
    {
        var task = CreateTask();
        var act = () => task.ChangePosition(-1);
        act.Should().Throw<DomainException>();
    }

    private static void SetStatus(TaskItem task, TaskStatus status)
    {
        if (status == TaskStatus.Todo)
            return;
        task.MoveTo(TaskStatus.InProgress);
        if (status == TaskStatus.InProgress)
            return;
        task.MoveTo(TaskStatus.Review);
        if (status == TaskStatus.Review)
            return;
        task.MoveTo(TaskStatus.Done);
    }

    private static TaskItem CreateTask()
    {
        var task = new TaskItem(Guid.NewGuid(), Guid.NewGuid(), "Task", "Description", TaskPriority.Medium, 1000);
        if (task.Status != TaskStatus.Todo)
            throw new InvalidOperationException("New tasks must start in Todo.");
        return task;
    }
}
