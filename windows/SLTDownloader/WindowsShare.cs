using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using WinRT;

namespace SLTDownloader;

internal static class WindowsShare
{
    private static readonly Guid DataTransferManagerIid = new("a5caee9b-8708-49d1-8d36-67d25a8da00c");

    [ComImport]
    [Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDataTransferManagerInterop
    {
        IntPtr GetForWindow([In] IntPtr appWindow, [In] ref Guid riid);
        void ShowShareUIForWindow(IntPtr appWindow);
    }

    public static void Show(IntPtr window, string path)
    {
        var interop = DataTransferManager.As<IDataTransferManagerInterop>();
        var iid = DataTransferManagerIid;
        var abi = interop.GetForWindow(window, ref iid);
        var manager = MarshalInterface<DataTransferManager>.FromAbi(abi);
        manager.DataRequested += (_, args) =>
        {
            var request = args.Request;
            request.Data.Properties.Title = Path.GetFileName(path);
            var file = StorageFile.GetFileFromPathAsync(path).AsTask().GetAwaiter().GetResult();
            request.Data.SetStorageItems([file]);
        };
        interop.ShowShareUIForWindow(window);
    }
}
