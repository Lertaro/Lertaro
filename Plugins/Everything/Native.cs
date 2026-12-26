using System.IO;
using System.Runtime.InteropServices;

namespace Lertaro.Plugins.Everything;

// Everything 1.5 SDK 3, Everything3.h. Never search the working directory for a DLL.
internal static partial class Native
{
    private const string Library = "Everything3";
    internal const uint RunCount = 10;

    static Native() => NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, ResolveLibrary);

    private static nint ResolveLibrary(string name, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != Library) return IntPtr.Zero;
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!Path.IsPathFullyQualified(programFiles)) throw new DllNotFoundException(Library);
        var dll = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "Everything3_x64.dll",
            Architecture.Arm64 => "Everything3_ARM64.dll",
            _ => throw new DllNotFoundException(Library)
        };
        return NativeLibrary.Load(Path.Combine(programFiles, "Everything 1.5a", "SDK", "dll", dll));
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint Everything3_ConnectW(string? instance);

    [LibraryImport(Library)]
    internal static partial int Everything3_ShutdownClient(nint client);

    [LibraryImport(Library)]
    internal static partial int Everything3_DestroyClient(nint client);

    [LibraryImport(Library)]
    internal static partial nint Everything3_CreateSearchState();

    [LibraryImport(Library)]
    internal static partial int Everything3_DestroySearchState(nint state);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int Everything3_SetSearchTextW(nint state, string text);

    [LibraryImport(Library)]
    internal static partial int Everything3_SetSearchMatchPath(nint state, int match);

    [LibraryImport(Library)]
    internal static partial int Everything3_SetSearchMatchCase(nint state, int match);

    [LibraryImport(Library)]
    internal static partial int Everything3_SetSearchViewportCount(nint state, nuint count);

    [LibraryImport(Library)]
    internal static partial int Everything3_SetSearchSort(nint state, uint propertyId, int ascending);

    [LibraryImport(Library)]
    internal static partial int Everything3_SetSearchSortMix(nint state, int mix);

    [LibraryImport(Library)]
    internal static partial nint Everything3_Search(nint client, nint state);

    [LibraryImport(Library)]
    internal static partial int Everything3_DestroyResultList(nint results);

    [LibraryImport(Library)]
    internal static partial nuint Everything3_GetResultListViewportCount(nint results);

    [LibraryImport(Library)]
    internal static partial int Everything3_IsFolderResult(nint results, nuint index);

    [LibraryImport(Library)]
    private static unsafe partial nuint Everything3_GetResultFullPathNameW(nint results, nuint index, char* buffer, nuint capacity);

    internal static unsafe string? ReadPath(nint results, nuint index, char[] buffer)
    {
        fixed (char* p = buffer)
        {
            var length = Everything3_GetResultFullPathNameW(results, index, p, (nuint)buffer.Length);
            // Do not open a partial path if the server returned more than Windows can address.
            return length > 0 && length < (nuint)buffer.Length - 1 ? new string(p, 0, (int)length) : null;
        }
    }
}
