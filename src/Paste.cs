using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace EdgeDock
{
    // A picture on the clipboard, such as a fresh screenshot, becomes a file in the open folder.
    public partial class PanelWindow
    {
        async void PastePicture(string dir)
        {
            BitmapSource pic = null;
            if (!ClipData.HasPicture) { FolderNote("剪贴板里没有文件或图片", 1800); return; }
            if (!await ClipData.Free(hwnd)) { FolderNote("剪贴板被占用，再试一次", 1800); return; }
            try { var d = Clipboard.GetDataObject(); if (d != null) pic = Picture(d); } catch (Exception e) { Util.Log(e); }
            if (pic == null) { FolderNote("剪贴板里没有文件或图片", 1800); return; }
            string stem = "截图 " + DateTime.Now.ToString("yyyy-MM-dd HHmmss"), to = Path.Combine(dir, stem + ".png");
            for (int n = 2; Exists(to); n++) to = Path.Combine(dir, stem + " (" + n + ").png");
            string error = await Task.Run(() =>
            {
                try
                {
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(pic));
                    using (var o = new FileStream(to, FileMode.CreateNew)) enc.Save(o);
                    return null;
                }
                catch (Exception e) { Util.Log(e); return e.Message; }
            });
            if (error != null) { FolderNote("没能存进去：" + error, 4000); return; }
            Remembered(Did.Created, "贴入「" + Short(Util.FileTitle(to)) + "」", new List<FileOps.Made> { new FileOps.Made { From = to, To = to } });
            if (Here == null || !Same(Here, dir)) return;
            picked.Clear(); picked.Add(to); FolderNote("已存成图片", 6000, true); RefreshFolder();
        }

        // For Explorer, which takes files only.
        async void CopyStashFile(StashItem i)
        {
            if (!Exists(i.File)) { Toast("文件已被移动或删除"); return; }
            Toast(await ClipData.SetFiles(hwnd, new[] { i.File }) ? "已复制文件" : "剪贴板被别的程序占着，稍后再试");
        }
    }
}