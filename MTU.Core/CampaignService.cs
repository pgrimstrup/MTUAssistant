using Microsoft.EntityFrameworkCore;
using MTU.Core.Data;

namespace MTU.Core;

public sealed record Campaign(
    int Id,
    string Name,
    int Day,
    int Year,
    int? LocationSectorId,
    string? LocationHex,
    bool IsActive
);

/// <summary>Lists, edits, switches and deletes campaigns. Each campaign has its own data file (see
/// <see cref="CampaignDatabases"/>): renaming a campaign renames its file, and deleting one deletes
/// its file.</summary>
public sealed class CampaignService(CampaignDatabases files)
{
    public event Action<Campaign?>? Changed;

    private async Task PublishAsync() =>
        Changed?.Invoke((await ListAsync()).FirstOrDefault(c => c.IsActive));

    private static Campaign ToCampaign(CampaignFile f) =>
        new(f.Id, f.Name, f.Day, f.Year, f.LocationSectorId, f.LocationHex, f.IsActive);

    public Task<IReadOnlyList<Campaign>> ListAsync() =>
        Task.FromResult<IReadOnlyList<Campaign>>(files.List().Select(ToCampaign).ToArray());

    /// <summary>Adds a campaign (Id 0), which gets a new file and becomes the active campaign, or
    /// updates one. A new name renames the campaign's file.</summary>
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
        // Two campaigns with exactly the same name would share a data file name.
        if (files.List().Any(c => c.Id != campaign.Id && c.Name == name))
            throw new ArgumentException($"There is already a campaign called {name}.");
        if (campaign.Id == 0)
        {
            files.Create(
                name,
                campaign.Day,
                campaign.Year,
                campaign.LocationSectorId,
                campaign.LocationHex
            );
            await PublishAsync();
            return;
        }
        var file =
            files.Find(campaign.Id)
            ?? throw new ArgumentException("The selected campaign no longer exists.");
        if (file.Name != name)
            files.Rename(campaign.Id, name);
        await using (var db = files.Open(campaign.Id))
        {
            var entity = await db.Campaigns.SingleAsync(c => c.Id == campaign.Id);
            entity.Day = campaign.Day;
            entity.Year = campaign.Year;
            entity.LocationSectorId = campaign.LocationSectorId;
            entity.LocationHex = campaign.LocationHex;
            await db.SaveChangesAsync();
        }
        await PublishAsync();
    }

    public async Task AdjustDateAsync(int id, int days)
    {
        await using (var db = files.Open(id))
        {
            var campaign = await db.Campaigns.SingleAsync(c => c.Id == id);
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

    /// <summary>Switches to another campaign.</summary>
    public async Task ActivateAsync(int id)
    {
        files.Activate(id);
        await PublishAsync();
    }

    /// <summary>Deletes a campaign and its data file.</summary>
    public async Task DeleteAsync(int id)
    {
        files.Delete(id);
        await PublishAsync();
    }
}
