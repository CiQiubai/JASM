using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.GamesService;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace GIMI_ModManager.WinUI.ViewModels.SubVms;

public partial class OverviewDockPanelVM : ObservableRecipient
{
    [Inject]
    public partial ILogger<OverviewDockPanelVM> Logger { get; set; }
    [Inject]
    public partial IGameService GameService { get; set; }

    public event EventHandler<FilterElementSelectedArgs>? FilterElementSelected;
    public ObservableCollection<ElementIcon> Elements { get; set; } = new();

    public ObservableCollection<ElementIcon> SelectedElements { get; set; } = new();

    [ObservableProperty]
    public partial bool IsInitialized { get; set; }

    public void Initialize()
    {
        var elements = GameService.GetElements().Where(e => !e.InternalNameEquals("None")).Reverse();

        foreach (var element in elements)
        {
            Elements.Add(new ElementIcon(element.DisplayName, element.ImageUri!.ToString(), element.InternalName));
        }

        IsInitialized = true;
    }


    public void ElementSelectionChanged(IEnumerable<ElementIcon> newItems, IEnumerable<ElementIcon> removedItems)
    {
        foreach (var elementIcon in newItems)
        {
            SelectedElements.Add(elementIcon);
        }

        foreach (var elementIcon in removedItems)
        {
            SelectedElements.Remove(elementIcon);
        }

        FilterElementSelected?.Invoke(this,
            new FilterElementSelectedArgs(SelectedElements.Select(e => e.InternalElementName)));
    }
}

public sealed class FilterElementSelectedArgs : EventArgs
{
    public string[] InternalElementNames { get; }

    public FilterElementSelectedArgs(IEnumerable<string> internalElementName)
    {
        InternalElementNames = internalElementName.ToArray();
    }
}

[DebuggerDisplay("{Element}|{ImageUri}")]
public partial class ElementIcon : ObservableObject
{
    public string Name { get; set; }
    public string ImageUri { get; set; }
    public string InternalElementName { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public ElementIcon(string name, string imageUri, string internalElementName)
    {
        Name = name;
        ImageUri = imageUri;
        InternalElementName = internalElementName;
    }
}