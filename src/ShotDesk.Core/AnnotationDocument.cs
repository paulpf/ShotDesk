using System.Collections.ObjectModel;

namespace ShotDesk.Core;

/// <summary>
/// Enthält die Annotationen eines Screenshots und eine begrenzte Undo/Redo-Historie.
/// Die Klasse kennt weder WPF noch Dateisystem und ist daher direkt testbar.
/// </summary>
public sealed class AnnotationDocument
{
    public const int HistoryLimit = 100;

    private readonly List<Annotation> _annotations = [];
    private readonly List<Annotation[]> _undoStack = [];
    private readonly List<Annotation[]> _redoStack = [];
    private readonly ReadOnlyCollection<Annotation> _readOnlyAnnotations;

    public AnnotationDocument()
    {
        _readOnlyAnnotations = _annotations.AsReadOnly();
    }

    /// <summary>Schreibgeschützte Sicht auf die aktuellen Annotationen in Zeichenreihenfolge.</summary>
    public IReadOnlyList<Annotation> Annotations => _readOnlyAnnotations;

    public bool CanUndo => _undoStack.Count > 0;

    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>Wird nach jeder inhaltlichen Änderung (inklusive Undo/Redo) ausgelöst.</summary>
    public event EventHandler? Changed;

    public void Add(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        if (_annotations.Any(existing => existing.Id == annotation.Id))
        {
            throw new ArgumentException("Eine Annotation mit dieser Id existiert bereits.", nameof(annotation));
        }

        SaveUndoState();
        _annotations.Add(annotation);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Entfernt die Annotation mit der angegebenen Id.</summary>
    public bool Remove(Guid id)
    {
        int index = FindIndex(id);
        if (index < 0)
        {
            return false;
        }

        SaveUndoState();
        _annotations.RemoveAt(index);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Ersetzt eine Annotation durch eine geänderte Fassung gleicher Id
    /// (z. B. nach Verschieben oder Stiländerung).
    /// </summary>
    public bool Replace(Annotation updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        int index = FindIndex(updated.Id);
        if (index < 0 || _annotations[index] == updated)
        {
            return false;
        }

        SaveUndoState();
        _annotations[index] = updated;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0)
        {
            return false;
        }

        Annotation[] previous = Pop(_undoStack);
        _redoStack.Add(_annotations.ToArray());
        Restore(previous);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0)
        {
            return false;
        }

        Annotation[] next = Pop(_redoStack);
        _undoStack.Add(_annotations.ToArray());
        TrimUndoStack();
        Restore(next);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Leert Dokument und Historie, ohne <see cref="Changed"/> auszulösen. Wird beim
    /// Laden eines neuen Screenshots verwendet; die Oberfläche aktualisiert sich dann
    /// über ihren eigenen Ladevorgang.
    /// </summary>
    public void Reset()
    {
        _annotations.Clear();
        _undoStack.Clear();
        _redoStack.Clear();
    }

    private int FindIndex(Guid id)
    {
        for (int i = 0; i < _annotations.Count; i++)
        {
            if (_annotations[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private void SaveUndoState()
    {
        _undoStack.Add(_annotations.ToArray());
        TrimUndoStack();
        _redoStack.Clear();
    }

    private void TrimUndoStack()
    {
        while (_undoStack.Count > HistoryLimit)
        {
            _undoStack.RemoveAt(0);
        }
    }

    private static Annotation[] Pop(List<Annotation[]> stack)
    {
        int last = stack.Count - 1;
        Annotation[] value = stack[last];
        stack.RemoveAt(last);
        return value;
    }

    private void Restore(Annotation[] snapshot)
    {
        _annotations.Clear();
        _annotations.AddRange(snapshot);
    }
}
