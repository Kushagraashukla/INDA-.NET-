using CommunityToolkit.Mvvm.ComponentModel;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;

namespace Inventory.Desktop.ViewModels.Infrastructure;

/// <summary>One choice in a catalogue picker. <see cref="Id"/> is the category id; the label of a sub-category shows its path under the category.</summary>
public sealed record CategoryChoice(Guid Id, string Label);

/// <summary>
/// The same Category → Subcategory → Model choice everywhere an item is picked or filtered. It is built only from the existing catalogue
/// (categories and item types of <see cref="ReferenceData"/>); nothing is hard-coded and nothing is stored, so there is one classification in the application.
/// Picking a category narrows the sub-categories, and picking either narrows the models. A choice whose branch has no usable item is not offered.
/// </summary>
public sealed partial class CatalogueFilter : ObservableObject
{
    private readonly ReferenceData _reference;
    private readonly Func<ItemTypeListItem, bool> _usable;
    private readonly Action _changed;
    private bool _updating;

    public CatalogueFilter(ReferenceData reference, Func<ItemTypeListItem, bool> usable, Action changed)
    {
        _reference = reference;
        _usable = usable;
        _changed = changed;
        Rebuild();
    }

    /// <summary>Top-level categories that contain at least one usable item.</summary>
    public IReadOnlyList<CategoryChoice> Categories { get; private set; } = [];

    /// <summary>Categories below the selected top-level category, labelled by their path.</summary>
    public IReadOnlyList<CategoryChoice> Subcategories { get; private set; } = [];

    /// <summary>Models inside the current category / sub-category choice.</summary>
    public IReadOnlyList<ItemTypeListItem> Models { get; private set; } = [];

    [ObservableProperty]
    public partial CategoryChoice? Category { get; set; }

    [ObservableProperty]
    public partial CategoryChoice? Subcategory { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? Model { get; set; }

    public bool HasSubcategories => Subcategories.Count > 0;

    /// <summary>True when any of the three choices is made.</summary>
    public bool IsActive => Category is not null || Subcategory is not null || Model is not null;

    /// <summary>Item types the current choice allows (everything usable when nothing is chosen).</summary>
    public IReadOnlySet<Guid> AllowedItemTypeIds => Model is { } m ? new HashSet<Guid> { m.Id } : Models.Select(i => i.Id).ToHashSet();

    partial void OnCategoryChanged(CategoryChoice? value)
    {
        if (_updating)
        {
            return;
        }

        _updating = true;
        Subcategory = null;
        Model = null;
        _updating = false;
        Rebuild();
        Notify();
    }

    partial void OnSubcategoryChanged(CategoryChoice? value)
    {
        if (_updating)
        {
            return;
        }

        _updating = true;
        Model = null;
        _updating = false;
        Rebuild();
        Notify();
    }

    partial void OnModelChanged(ItemTypeListItem? value)
    {
        if (!_updating)
        {
            Notify();
        }
    }

    /// <summary>Clears all three choices.</summary>
    public void Clear()
    {
        _updating = true;
        Category = null;
        Subcategory = null;
        Model = null;
        _updating = false;
        Rebuild();
        Notify();
    }

    /// <summary>Re-reads the catalogue (after the reference data was refreshed).</summary>
    public void Rebuild()
    {
        var categories = _reference.Categories.Where(c => c.IsActive).ToList();
        var items = _reference.ItemTypes.Where(i => i.IsActive && _usable(i)).ToList();
        var byParent = categories.ToLookup(c => c.ParentCategoryId);

        HashSet<Guid> Subtree(Guid id)
        {
            var set = new HashSet<Guid> { id };
            var queue = new Queue<Guid>([id]);
            while (queue.Count > 0)
            {
                foreach (var child in byParent[queue.Dequeue()])
                {
                    if (set.Add(child.Id))
                    {
                        queue.Enqueue(child.Id);
                    }
                }
            }

            return set;
        }

        bool HasItems(Guid id) { var tree = Subtree(id); return items.Any(i => tree.Contains(i.CategoryId)); }

        Categories = [.. categories.Where(c => c.ParentCategoryId is null && HasItems(c.Id)).OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new CategoryChoice(c.Id, c.Name))];

        var subs = new List<CategoryChoice>();
        if (Category is { } root)
        {
            void Walk(Guid parent, string path)
            {
                foreach (var child in byParent[parent].OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    var label = path.Length == 0 ? child.Name : $"{path} › {child.Name}";
                    if (HasItems(child.Id))
                    {
                        subs.Add(new CategoryChoice(child.Id, label));
                    }

                    Walk(child.Id, label);
                }
            }

            Walk(root.Id, string.Empty);
        }

        Subcategories = subs;

        var scope = Subcategory?.Id ?? Category?.Id;
        var allowed = scope is { } s ? Subtree(s) : null;
        Models = [.. items.Where(i => allowed is null || allowed.Contains(i.CategoryId)).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase)];
        OnPropertyChanged(nameof(Categories));
        OnPropertyChanged(nameof(Subcategories));
        OnPropertyChanged(nameof(Models));
        OnPropertyChanged(nameof(HasSubcategories));
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(IsActive));
        _changed();
    }
}
