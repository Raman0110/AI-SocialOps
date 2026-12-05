namespace SocialOps.Api.Features.Conversations.Application.Dtos;

/// <summary>Narrows the inbox by owner. A null <see cref="UserId"/> means unassigned.</summary>
public sealed record AssigneeFilter(Guid? UserId)
{
    public static bool TryParse(string? value, Guid? currentUserId, out AssigneeFilter? filter)
    {
        filter = null;

        if (string.IsNullOrWhiteSpace(value)) return true;

        if (value.Equals("unassigned", StringComparison.OrdinalIgnoreCase))
        {
            filter = new AssigneeFilter((Guid?)null);
        }
        else if (value.Equals("me", StringComparison.OrdinalIgnoreCase))
        {
            if (currentUserId is null) return false;

            filter = new AssigneeFilter(currentUserId);
        }
        else if (Guid.TryParse(value, out var userId) && userId != Guid.Empty)
        {
            filter = new AssigneeFilter(userId);
        }

        return filter is not null;
    }
}
