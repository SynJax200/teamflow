using FluentAssertions;
using TeamFlow.Domain;
using TeamFlow.Domain.Exceptions;

namespace TeamFlow.UnitTests;

public sealed class OutboxEmailTests
{
    [Fact]
    public void New_email_is_immediately_claimable()
    {
        var email = new OutboxEmail("person@example.com", "Subject", "Body");
        email.TryStart(DateTime.UtcNow).Should().BeTrue();
        email.Status.Should().Be(OutboxEmailStatus.Processing);
    }

    [Fact]
    public void Active_processing_lease_cannot_be_stolen()
    {
        var email = new OutboxEmail("person@example.com", "Subject", "Body");
        var now = DateTime.UtcNow;
        email.TryStart(now).Should().BeTrue();

        email.TryStart(now.AddMinutes(9)).Should().BeFalse();
        email.TryStart(now.AddMinutes(11)).Should().BeTrue();
    }

    [Fact]
    public void Failed_attempt_schedules_exponential_retry()
    {
        var email = new OutboxEmail("person@example.com", "Subject", "Body");
        var now = DateTime.UtcNow;
        email.TryStart(now).Should().BeTrue();

        email.Fail("SMTP unavailable", now, 3);

        email.Status.Should().Be(OutboxEmailStatus.Pending);
        email.AttemptCount.Should().Be(1);
        email.NextAttemptAt.Should().Be(now.AddSeconds(15));
        email.TryStart(now.AddSeconds(14)).Should().BeFalse();
        email.TryStart(now.AddSeconds(15)).Should().BeTrue();
    }

    [Fact]
    public void Terminal_failure_stops_future_attempts()
    {
        var email = new OutboxEmail("person@example.com", "Subject", "Body");
        var now = DateTime.UtcNow;
        email.TryStart(now).Should().BeTrue();
        email.Fail("Rejected", now, 1);

        email.Status.Should().Be(OutboxEmailStatus.Failed);
        email.TryStart(now.AddDays(1)).Should().BeFalse();
    }

    [Fact]
    public void Successful_delivery_is_terminal_and_clears_error()
    {
        var email = new OutboxEmail("person@example.com", "Subject", "Body");
        var now = DateTime.UtcNow;
        email.TryStart(now).Should().BeTrue();
        email.Fail("Temporary failure", now, 3);
        email.TryStart(now.AddSeconds(15)).Should().BeTrue();

        email.Complete(now.AddSeconds(20));

        email.Status.Should().Be(OutboxEmailStatus.Sent);
        email.LastError.Should().BeNull();
        email.SentAt.Should().Be(now.AddSeconds(20));
    }

    [Theory]
    [InlineData("", "Subject", "Body")]
    [InlineData("person@example.com", "Bad\r\nSubject", "Body")]
    [InlineData("person@example.com", "Subject", "")]
    public void Invalid_email_content_is_rejected(string to, string subject, string body)
    {
        var act = () => new OutboxEmail(to, subject, body);
        act.Should().Throw<DomainException>();
    }
}
