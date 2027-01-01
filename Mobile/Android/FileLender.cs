using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using Uri = Android.Net.Uri;

namespace BoltAction.Android;

/// <summary>Lets the app that the player chose read the one file that is sent. Nothing else can be read.</summary>
[ContentProvider(["game.boltaction.phone.files"], Exported = false, GrantUriPermissions = true)]
public sealed class FileLender : ContentProvider
{
    private static readonly Dictionary<string, string> Lent = [];

    /// <summary>The address under which another app can read a file.</summary>
    internal static string Lend(string path)
    {
        var name = Path.GetFileName(path);
        lock (Lent) Lent[name] = path;
        return name;
    }

    /// <summary>The type of a file by its ending.</summary>
    internal static string TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch { ".pdf" => "application/pdf", ".xml" => "text/xml", _ => "application/octet-stream" };

    private static string? Find(Uri? uri) { lock (Lent) return uri?.LastPathSegment is { } name && Lent.TryGetValue(name, out var path) && File.Exists(path) ? path : null; }

    public override bool OnCreate() => true;
    public override string? GetType(Uri uri) => TypeOf(uri.LastPathSegment ?? "");
    public override ParcelFileDescriptor? OpenFile(Uri uri, string mode) =>
        Find(uri) is { } path && mode == "r" ? ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly) : throw new Java.IO.FileNotFoundException(uri.ToString());

    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        if (Find(uri) is not { } path) return null;
        var columns = projection ?? [IOpenableColumns.DisplayName, IOpenableColumns.Size];
        var answer = new MatrixCursor(columns);
        var row = answer.NewRow()!;
        foreach (var c in columns)
            row.Add(c == IOpenableColumns.DisplayName ? Path.GetFileName(path) : c == IOpenableColumns.Size ? new FileInfo(path).Length : null);
        return answer;
    }

    public override Uri? Insert(Uri uri, ContentValues? values) => null;
    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
    public override int Delete(Uri uri, string? selection, string[]? selectionArgs) => 0;
}
