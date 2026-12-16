using System.Collections.ObjectModel;
using OnyxStudio.Assets;

namespace OnyxStudio.App.ViewModels;

public sealed class FolderNode : ObservableObject
{
    private bool _hasUnrealizedChildren;
    private bool _isExpanded;
    private bool _loaded;

    public FolderNode(string path, string name, bool hasChildren)
    {
        Path = path;
        Name = name;
        _hasUnrealizedChildren = hasChildren;
    }

    public string Name { get; }

    public string Path { get; }

    public ObservableCollection<FolderNode> Children { get; } = [];

    public override string ToString() => Name;

    public bool HasUnrealizedChildren
    {
        get => _hasUnrealizedChildren;
        private set => Set(ref _hasUnrealizedChildren, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public void LoadChildren()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        HasUnrealizedChildren = false;
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(Path)
                         .Where(directory => !AssetPathGuard.IsProtected(directory))
                         .OrderBy(directory => System.IO.Path.GetFileName(directory), StringComparer.OrdinalIgnoreCase))
            {
                var hasChildren = false;
                try
                {
                    hasChildren = Directory.EnumerateDirectories(directory).Any();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    hasChildren = false;
                }

                Children.Add(new FolderNode(directory, System.IO.Path.GetFileName(directory), hasChildren));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A locked folder is shown without children.
        }
    }
}
