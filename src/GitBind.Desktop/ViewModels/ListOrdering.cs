using System.Collections.ObjectModel;
using GitBind.Application.Settings;

namespace GitBind.Desktop.ViewModels;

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
    internal abstract object? GetMoveTarget(bool down, bool toEdge);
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
        _originalIndex = _index = IndexOfRow(source);
        _canContinue = canContinue;
        _save = save;
        _canMove = canMove ?? (_ => true);
    }

    private bool MatchesExpected => ListOrdering.SameInstances(_items, _expected);

    private int IndexOfRow(T row)
    {
        for (var i = 0; i < _expected.Count; i++)
            if (ReferenceEquals(_expected[i], row)) return i;
        return -1;
    }
    public override bool IsValid => _index >= 0 && !_finished && !_committing && MatchesExpected && _canContinue();
    public override bool HasChanges => _index != _originalIndex;

    // 菜单只沿当前可见序列移动，与拖动使用相同的固定项边界。
    internal override object? GetMoveTarget(bool down, bool toEdge)
    {
        var step = down ? 1 : -1;
        T? target = null;
        for (var i = _index + step; (uint)i < (uint)_expected.Count; i += step)
        {
            if (!_canMove(_expected[i])) break;
            target = _expected[i];
            if (!toEdge) break;
        }
        return target;
    }

    public override bool Move(object target, bool after)
    {
        if (!IsValid || target is not T row || ReferenceEquals(row, _source) || !_canMove(row)) return false;
        var targetIndex = IndexOfRow(row);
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
    // 拖动每帧都校验集合，直接按索引比较，避免创建枚举器或把同值的新行当成原对象。
    public static bool SameInstances<T>(IReadOnlyList<T> rows, IReadOnlyList<T> expected) where T : class
    {
        if (rows.Count != expected.Count) return false;
        for (var i = 0; i < rows.Count; i++)
            if (!ReferenceEquals(rows[i], expected[i])) return false;
        return true;
    }

    // 切页时通常只有实体快照变化，ID 同序就直接回填，不分配整表索引。
    public static bool SameOrder<TRow, TModel>(IReadOnlyList<TRow> rows, IReadOnlyList<TModel> models,
        Func<TRow, Guid> rowId, Func<TModel, Guid> modelId)
    {
        if (rows.Count != models.Count) return false;
        for (var i = 0; i < rows.Count; i++)
            if (rowId(rows[i]) != modelId(models[i])) return false;
        return true;
    }

    public static void RefreshRows<TRow, TModel>(ObservableCollection<TRow> rows, IReadOnlyList<TModel> models,
        Func<TRow, Guid> rowId, Func<TModel, Guid> modelId, Action<TRow, TModel> update, Func<TModel, TRow> create)
    {
        if (SameOrder(rows, models, rowId, modelId))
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
