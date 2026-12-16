namespace OnyxStudio.AppLogic;

/// <summary>
/// Bounded undo/redo history used by the UAsset workbench. The caller captures the current state
/// before an edit and passes it to <see cref="PushEdit"/>; undo/redo follow a begin/complete/cancel
/// protocol so a failed restore can put the snapshot back without losing the other stack.
/// </summary>
public sealed class UAssetUndoHistory<T>
{
    private readonly List<T> _undo = [];
    private readonly List<T> _redo = [];
    private readonly Func<T, string>? _describe;

    public UAssetUndoHistory(int limit = 20, Func<T, string>? describe = null)
    {
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "The undo limit must be at least 1.");
        }

        Limit = limit;
        _describe = describe;
    }

    public int Limit { get; }

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public IReadOnlyList<T> UndoEntries => _undo;

    public IReadOnlyList<T> RedoEntries => _redo;

    public string NextUndoLabel => _undo.Count > 0 ? Label(_undo[^1]) : string.Empty;

    public string NextRedoLabel => _redo.Count > 0 ? Label(_redo[^1]) : string.Empty;

    /// <summary>Registers a new edit: pushes the snapshot, trims the oldest entry and clears redo.</summary>
    public void PushEdit(T snapshot)
    {
        _undo.Add(snapshot);
        if (_undo.Count > Limit)
        {
            _undo.RemoveRange(0, _undo.Count - Limit);
        }

        _redo.Clear();
    }

    /// <summary>Removes and returns the newest undo snapshot. Returns false when undo is empty.</summary>
    public bool TryBeginUndo(out T target)
    {
        if (_undo.Count == 0)
        {
            target = default!;
            return false;
        }

        target = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        return true;
    }

    /// <summary>Puts a snapshot back after a failed undo; the redo stack stays untouched.</summary>
    public void CancelUndo(T target)
    {
        _undo.Add(target);
        if (_undo.Count > Limit)
        {
            _undo.RemoveRange(0, _undo.Count - Limit);
        }
    }

    /// <summary>Completes an undo by storing the state that was current before the undo on the redo stack.</summary>
    public void CompleteUndo(T currentStateBeforeUndo)
    {
        _redo.Add(currentStateBeforeUndo);
        if (_redo.Count > Limit)
        {
            _redo.RemoveRange(0, _redo.Count - Limit);
        }
    }

    /// <summary>Removes and returns the newest redo snapshot. Returns false when redo is empty.</summary>
    public bool TryBeginRedo(out T target)
    {
        if (_redo.Count == 0)
        {
            target = default!;
            return false;
        }

        target = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        return true;
    }

    /// <summary>Puts a snapshot back after a failed redo; the undo stack stays untouched.</summary>
    public void CancelRedo(T target)
    {
        _redo.Add(target);
        if (_redo.Count > Limit)
        {
            _redo.RemoveRange(0, _redo.Count - Limit);
        }
    }

    /// <summary>Completes a redo by storing the state that was current before the redo on the undo stack.</summary>
    public void CompleteRedo(T currentStateBeforeRedo)
    {
        _undo.Add(currentStateBeforeRedo);
        if (_undo.Count > Limit)
        {
            _undo.RemoveRange(0, _undo.Count - Limit);
        }
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    public string Label(T snapshot)
    {
        var label = _describe?.Invoke(snapshot);
        return string.IsNullOrWhiteSpace(label) ? "last edit" : label!;
    }
}
