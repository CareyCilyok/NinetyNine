using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Maintenance;

/// <summary>What the owner wants changed on one account.</summary>
/// <param name="Player">Its display name now, exactly as shown.</param>
/// <param name="NewDisplayName">A new display name, or null to leave it.</param>
/// <param name="ClearFargo">Blank the Fargo rating.</param>
public sealed record PlayerEdit(string Player, string? NewDisplayName, bool ClearFargo);

/// <summary>Corrections to one account, made by the owner from the host.</summary>
public sealed class PlayerEditService(IPlayerRepository players, IPlayerService playerService)
{
    /// <summary>
    /// Works out the changes and, with <paramref name="apply"/>, makes them.
    /// Returns a line for each. Refuses a name that is taken or not allowed.
    /// </summary>
    public async Task<ServiceResult<IReadOnlyList<string>>> EditAsync(
        PlayerEdit edit, bool apply, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (await players.GetByDisplayNameAsync(edit.Player, ct) is not { } player)
            return ServiceResult<IReadOnlyList<string>>.Fail(
                "PlayerNotFound", $"No player is called '{edit.Player}'. Names are case-sensitive.");

        var changes = new List<string>();
        if (edit.NewDisplayName is { } name && name != player.DisplayName)
        {
            if (!await playerService.IsDisplayNameAvailableAsync(name, ct))
                return ServiceResult<IReadOnlyList<string>>.Fail(
                    "NameNotAvailable", $"'{name}' is taken or is not an allowed name.");
            changes.Add($"display name: {player.DisplayName} -> {name}");
            player.DisplayName = name;
        }

        if (edit.ClearFargo && player.FargoRating is { } fargo)
        {
            changes.Add($"Fargo: {fargo} -> blank");
            player.FargoRating = null;
        }

        if (apply && changes.Count > 0) await players.UpdateAsync(player, ct);
        return ServiceResult<IReadOnlyList<string>>.Ok(changes);
    }
}
