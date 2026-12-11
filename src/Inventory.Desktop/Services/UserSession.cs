using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Api;

namespace Inventory.Desktop.Services;

/// <summary>
/// The signed-in user and their working context: identity, the organizational unit they are
/// working in, and what they can do there. Shared by the shell and every page.
/// </summary>
public sealed partial class UserSession : ObservableObject
{
    [ObservableProperty]
    public partial Guid? UserId { get; set; }

    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial UnitListItem? CurrentUnit { get; set; }

    [ObservableProperty]
    public partial DateTime? SignedInAt { get; set; }

    /// <summary>Own identity and grants (GET /api/session/me); null until loaded.</summary>
    [ObservableProperty]
    public partial SessionProfile? Profile { get; set; }

    /// <summary>Every unit in the hierarchy (readable by any active user).</summary>
    public ObservableCollection<UnitListItem> Units { get; } = [];

    public IReadOnlySet<Capability> Capabilities { get; private set; } = new HashSet<Capability>();

    public bool IsSignedIn => UserId is not null;

    /// <summary>Raised after the working unit or the capabilities change.</summary>
    public event EventHandler? ContextChanged;

    /// <summary>A page asks the shell to switch to one of the user's own profile grants (the user chose it; nothing is switched automatically).</summary>
    public event EventHandler<Guid>? ProfileSwitchRequested;

    public void RequestProfileSwitch(Guid userRoleId) => ProfileSwitchRequested?.Invoke(this, userRoleId);

    /// <summary>The active profile's grant, if any.</summary>
    public ProfileGrant? ActiveGrant => Profile is { ActiveUserRoleId: { } id } p ? p.Grants.FirstOrDefault(g => g.UserRoleId == id) : null;

    public bool Can(Capability capability) => Capabilities.Contains(capability);

    public void SetContext(UnitListItem? unit, IReadOnlySet<Capability> capabilities)
    {
        CurrentUnit = unit;
        Capabilities = capabilities;
        OnPropertyChanged(nameof(Capabilities));
        ContextChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Start(Guid userId, string username, DateTime signedInAtUtc)
    {
        UserId = userId;
        Username = username;
        SignedInAt = signedInAtUtc;
        OnPropertyChanged(nameof(IsSignedIn));
    }

    public void End()
    {
        UserId = null;
        Username = string.Empty;
        SignedInAt = null;
        Profile = null;
        CurrentUnit = null;
        Units.Clear();
        Capabilities = new HashSet<Capability>();
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(Capabilities));
    }

    /// <summary>The unit's path from the top of the hierarchy, e.g. "HQ › 1 Bn › A Coy".</summary>
    public string PathOf(Guid unitId)
    {
        var byId = Units.ToDictionary(u => u.Id);
        var names = new List<string>();
        for (var current = byId.GetValueOrDefault(unitId); current is not null && names.Count < 32; current = current.ParentUnitId is { } p ? byId.GetValueOrDefault(p) : null)
        {
            names.Add(current.ShortName ?? current.Name);
        }

        names.Reverse();
        return string.Join(" › ", names);
    }
}
