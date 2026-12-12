using System.Collections.ObjectModel;
using GitBinder.Application.Settings;

namespace GitBinder.Desktop.ViewModels;

public interface IListOrderHost
{
    bool CanReorder(ListOrderScope scope, object item);
    ListOrderPreview? BeginReorderPreview(ListOrderScope scope, object source);
    void ReportReorderFailure();
}

public abstract class ListOrderPreview
{
    public abstract bool IsValid { get; }
    public abstract bool HasChanges { get; }
    public abstract bool Move(object target, bool after);
    public abstract void Cancel();
    public abstract Task CommitAsync();
}

/// <summary>仅移动展示集合。提交前持有原顺序，取消时不覆盖外部加载/筛选产生的新集合。</summary>
public sealed class ListOrderPreview<T> : ListOrderPreview where T : class
{
    private readonly ObservableCollection<T> _items;
    private readonly T _source;
    private readonly T[] _original;
    private readonly List<T> _expected;
    private readonly int _originalIndex;
    private int _index;
    private readonly Func<bool> _canContinue;
    private readonly Func<IReadOnlyList<T>, IReadOnlyList<T>, Task<bool>> _save;
    private readonly Func<T, bool> _canMove;
    private bool _finished;
    private bool _committing;

    public ListOrderPreview(ObservableCollection<T> items, T source, Func<bool> canContinue,
        Func<IReadOnlyList<T>, IReadOnlyList<T>, Task<bool>> save, Func<T, bool>? canMove = null)
    {
        _items = items;
        _source = source;
        _original = items.ToArray();
        _expected = new List<T>(_original);
        _originalIndex = _index = _expected.FindIndex(item => ReferenceEquals(item, source));
        _canContinue = canContinue;
        _save = save;
        _canMove = canMove ?? (_ => true);
    }

    private bool MatchesExpected => _items.SequenceEqual(_expected, ReferenceEqualityComparer.Instance);
    public override bool IsValid => _index >= 0 && !_finished && !_committing && MatchesExpected && _canContinue();
    public override bool HasChanges => _index != _originalIndex;

    public override bool Move(object target, bool after)
    {
        if (!IsValid || target is not T row || ReferenceEquals(row, _source) || !_canMove(row)) return false;
        var targetIndex = _expected.FindIndex(item => ReferenceEquals(item, row));
        if (targetIndex < 0) return false;
        // 移走源项后，位于它后面的目标索引会前移一位。
        var next = targetIndex + (after ? 1 : 0) - (_index < targetIndex ? 1 : 0);
        if (next == _index) return false;
        var previous = _index;
        _expected.RemoveAt(previous);
        _expected.Insert(next, _source);
        _index = next;
        _items.Move(previous, next);
        return true;
    }

    public override void Cancel()
    {
        if (_finished || _committing) return;
        _finished = true;
        // 若筛选/加载已换掉条目，保留新数据，不能把旧行重新放回。
        if (HasChanges && MatchesExpected) _items.Move(_index, _originalIndex);
    }

    public override async Task CommitAsync()
    {
        if (!IsValid) { Cancel(); return; }
        if (!HasChanges) { _finished = true; return; }
        var saved = false;
        _committing = true;
        try { saved = await _save(_original, _expected); }
        finally
        {
            _committing = false;
            if (saved) _finished = true;
            else Cancel();
        }
    }
}

internal static class ListOrdering
{
    // 账号和平台切页时通常只有实体快照变化，ID 同序就直接回填，不分配整表索引。
    public static void RefreshRows<TRow, TModel>(ObservableCollection<TRow> rows, IReadOnlyList<TModel> models,
        Func<TRow, Guid> rowId, Func<TModel, Guid> modelId, Action<TRow, TModel> update, Func<TModel, TRow> create)
    {
        if (rows.Count == models.Count && rows.Select(rowId).SequenceEqual(models.Select(modelId)))
        {
            for (var i = 0; i < rows.Count; i++) update(rows[i], models[i]);
            return;
        }

        var existing = rows.ToDictionary(rowId);
        var next = new TRow[models.Count];
        for (var i = 0; i < models.Count; i++)
        {
            var model = models[i];
            if (existing.TryGetValue(modelId(model), out var row)) update(row, model);
            else row = create(model);
            next[i] = row;
        }
        Synchronize(rows, next);
    }

    // Move 保留条目与集合实例，避免排序后重建所有卡片及重置滚动位置。
    public static void Synchronize<T>(ObservableCollection<T> items, IReadOnlyList<T> next)
    {
        // 收窄筛选时直接移除不匹配项，避免先搬动所有保留项再从尾部删除。
        if (items.Count > next.Count)
        {
            var keep = next.ToHashSet();
            for (var i = items.Count - 1; i >= 0; i--)
                if (!keep.Contains(items[i])) items.RemoveAt(i);
        }
        for (var i = 0; i < next.Count; i++)
        {
            if (i == items.Count) { items.Add(next[i]); continue; }
            if (EqualityComparer<T>.Default.Equals(items[i], next[i])) continue;
            var oldIndex = items.IndexOf(next[i]);
            if (oldIndex >= 0) items.Move(oldIndex, i);
            else items.Insert(i, next[i]);
        }
        while (items.Count > next.Count) items.RemoveAt(items.Count - 1);
    }

    public static void Apply<T>(ObservableCollection<T> items, IReadOnlyList<Guid> ids, Func<T, Guid> getId)
    {
        var ranks = ids.Select((id, index) => (id, index)).ToDictionary(entry => entry.id, entry => entry.index);
        Synchronize(items, items.OrderBy(item => ranks.GetValueOrDefault(getId(item), int.MaxValue)).ToArray());
    }
}
