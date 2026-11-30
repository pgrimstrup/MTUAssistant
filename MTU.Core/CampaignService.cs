using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

/// <summary>A campaign. Key is its data file's name without the extension, the slug of its name;
/// a campaign that has not been saved yet has an empty Key. IsActive marks the campaign in use.</summary>
public sealed record Campaign(
    string Key,
    string Name,
    int Day,
    int Year,
    int? LocationSectorId,
    string? LocationHex,
    bool IsActive
);

/// <summary>Lists, adds, edits, switches and deletes campaigns. Each campaign is one data file in
/// the user's folder, and the campaign in use is shared by every open tab, so this service is a
/// singleton and <see cref="Changed"/> reaches all of them.</summary>
public sealed class CampaignService(CampaignLibrary library, CampaignStore store)
{
    /// <summary>Raised with the campaign now in use after any change to it or to which one it is.
    /// It can be raised from another tab's thread, so handlers must marshal to their own.</summary>
    public event Action<Campaign?>? Changed;

    private async Task PublishAsync()
    {
        var active = await CurrentAsync();
        foreach (var handler in Changed?.GetInvocationList() ?? [])
            try
            {
                ((Action<Campaign?>)handler)(active);
            }
            catch (Exception)
            {
                // One tab failing to react must not stop the others from hearing of the change.
            }
    }

    private Campaign ToCampaign(CampaignFile file) =>
        new(
            file.Key,
            file.Name,
            file.Day,
            file.Year,
            file.LocationSectorId,
            file.LocationHex,
            file.Key == library.CurrentKey
        );

    public Task<IReadOnlyList<Campaign>> ListAsync() =>
        Task.FromResult<IReadOnlyList<Campaign>>(library.List().Select(ToCampaign).ToArray());

    /// <summary>The campaign in use, or null when there is none.</summary>
    public async Task<Campaign?> CurrentAsync() =>
        (await ListAsync()).FirstOrDefault(c => c.IsActive);

    /// <summary>Adds a campaign (empty Key) and makes it the one in use, or updates an existing
    /// one. Renaming a campaign renames its data file to match.</summary>
    public async Task SaveAsync(Campaign campaign)
    {
        var name = campaign.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 120)
            throw new ArgumentException("Enter a campaign name of up to 120 characters.");
        if (campaign.Day is < 1 or > 365)
            throw new ArgumentException("Day must be between 1 and 365.");
        if (campaign.Year < 1)
            throw new ArgumentException("Year must be at least 1.");
        if ((campaign.LocationSectorId is null) != (campaign.LocationHex is null))
            throw new ArgumentException("Select a valid current location.");
        if (campaign.Key.Length == 0)
        {
            var created = library.Create(
                name,
                campaign.Day,
                campaign.Year,
                campaign.LocationSectorId,
                campaign.LocationHex
            );
            library.Select(created.Key);
        }
        else
        {
            library.RequireFreeName(campaign.Key, name);
            await using (var db = store.Write(campaign.Key))
            {
                var entity = await db.Campaigns.OrderBy(c => c.Id).FirstAsync();
                entity.Name = name;
                entity.Day = campaign.Day;
                entity.Year = campaign.Year;
                entity.LocationSectorId = campaign.LocationSectorId;
                entity.LocationHex = campaign.LocationHex;
                await db.SaveChangesAsync();
            }
            library.Rename(campaign.Key, name);
        }
        await PublishAsync();
    }

    public async Task AdjustDateAsync(string key, int days)
    {
        await using (var db = store.Write(key))
        {
            var campaign = await db.Campaigns.OrderBy(c => c.Id).FirstAsync();
            var absoluteDay = ((long)campaign.Year - 1) * 365 + campaign.Day - 1 + days;
            if (absoluteDay < 0 || absoluteDay >= (long)int.MaxValue * 365)
                throw new ArgumentException(
                    "The resulting campaign date is outside the supported range."
                );
            campaign.Year = (int)(absoluteDay / 365) + 1;
            campaign.Day = (int)(absoluteDay % 365) + 1;
            await db.SaveChangesAsync();
        }
        await PublishAsync();
    }

    /// <summary>Switches to another campaign: from now on its data file is the one in use.</summary>
    public async Task ActivateAsync(string key)
    {
        library.Select(key);
        await PublishAsync();
    }

    /// <summary>Deletes a campaign and its data file.</summary>
    public async Task DeleteAsync(string key)
    {
        library.Delete(key);
        await PublishAsync();
    }
}
