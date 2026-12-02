using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.Localization;

/// <summary>
/// Holds <see cref="DependencyObject"/>s weakly so navigating away from a page does not keep it alive
/// just because it carries a localization Uid.
/// </summary>
internal sealed class DependencyObjectWeakReferences
{
    private readonly Lock _lock = new();
    private readonly List<WeakReference<DependencyObject>> _references = [];

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _references.Count;
            }
        }
    }

    public void Add(DependencyObject dependencyObject)
    {
        lock (_lock)
        {
            _references.Add(new WeakReference<DependencyObject>(dependencyObject));
        }
    }

    /// <summary>Returns the objects that are still alive and drops the collected ones.</summary>
    public IReadOnlyList<DependencyObject> GetAliveDependencyObjects()
    {
        lock (_lock)
        {
            var alive = new List<DependencyObject>(_references.Count);

            for (var i = _references.Count - 1; i >= 0; i--)
            {
                if (_references[i].TryGetTarget(out var dependencyObject))
                    alive.Add(dependencyObject);
                else
                    _references.RemoveAt(i);
            }

            return alive;
        }
    }
}
