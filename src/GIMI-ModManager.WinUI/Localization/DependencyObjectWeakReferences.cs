using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.Localization;

/// <summary>
/// 以弱引用的方式持有 <see cref="DependencyObject"/>，避免仅因元素带有本地化 Uid
/// 而导致页面在导航离开后无法被回收。
/// </summary>
internal sealed class DependencyObjectWeakReferences
{
    // 该集合可能被多个线程访问，因此统一用锁保护
    private readonly Lock _lock = new();
    private readonly List<WeakReference<DependencyObject>> _references = [];

    /// <summary>当前记录的引用总数（包含已被回收的引用）。</summary>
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

    /// <summary>以弱引用方式记录一个依赖对象。</summary>
    /// <param name="dependencyObject">要跟踪的依赖对象。</param>
    public void Add(DependencyObject dependencyObject)
    {
        lock (_lock)
        {
            _references.Add(new WeakReference<DependencyObject>(dependencyObject));
        }
    }

    /// <summary>返回仍然存活的依赖对象，并移除已被回收的引用。</summary>
    /// <returns>仍然存活的依赖对象列表。</returns>
    public IReadOnlyList<DependencyObject> GetAliveDependencyObjects()
    {
        lock (_lock)
        {
            var alive = new List<DependencyObject>(_references.Count);

            // 倒序遍历，以便在遍历过程中安全地按索引移除失效引用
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
