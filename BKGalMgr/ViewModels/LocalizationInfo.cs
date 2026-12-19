using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace BKGalMgr.ViewModels;

[Serializable]
public partial class LocalizationInfo : ObservableObject
{
    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    [JsonIgnore]
    public partial string JsonPath { get; set; }

    [ObservableProperty]
    public partial string StartupName { get; set; }

    [ObservableProperty]
    public partial DateTime CreateDate { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial string Description { get; set; }

    [ObservableProperty]
    public partial bool EnableLocalEmulator { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<ContributorInfo> Contributors { get; set; } = new();

    [JsonIgnore]
    public string FolderPath => Path.GetDirectoryName(JsonPath);

    [JsonIgnore]
    public string ZipPath => Path.Combine(FolderPath, GlobalInfo.LocalizationZipName);

    public LocalizationInfo() { }

    public static LocalizationInfo Open(string dirPath)
    {
        var path = Path.Combine(dirPath, GlobalInfo.LocalizationJsonName);
        if (!File.Exists(path))
            return null;

        var localizationInfo = JsonMisc.Deserialize<LocalizationInfo>(File.ReadAllBytes(path));
        if (localizationInfo == null)
            return null;

        localizationInfo.JsonPath = path;
        if (!localizationInfo.IsValid())
            return null;

        if (!File.Exists(localizationInfo.ZipPath))
            return null;

        return localizationInfo;
    }

    public bool IsValid()
    {
        return !Name.IsNullOrEmpty() && !JsonPath.IsNullOrEmpty();
    }

    public void SetGamePath(string dirPath)
    {
        JsonPath = Path.Combine(
            dirPath,
            GlobalInfo.LocalizationsFolderName,
            CreateDate.ToString(GlobalInfo.FolderFormatStr),
            GlobalInfo.LocalizationJsonName
        );
    }

    public void SaveJsonFile()
    {
        string jsonStr = JsonMisc.Serialize(this);
        Directory.CreateDirectory(FolderPath);
        File.WriteAllText(JsonPath, jsonStr);
    }

    [RelayCommand]
    [property: JsonIgnore]
    public void OpenJsonFolder()
    {
        Process.Start("explorer", FolderPath);
    }

    public async Task CompressLocalizationFolder(string localizationFolderPath)
    {
        if (!Directory.Exists(localizationFolderPath))
            return;
        var ret = await FileSystemMisc.CreateZipFromDirectoryAsync(localizationFolderPath, ZipPath, App.ZipLevel());
        if (!ret.success)
        {
            App.ShowErrorMessage(ret.message);
            return;
        }
        SaveJsonFile();
    }

    public async Task CopyLocalizationToFolder(string targetFolderPath)
    {
        await FileSystemMisc.CopyFileAsync(JsonPath, Path.Combine(targetFolderPath, GlobalInfo.LocalizationJsonName));
        await FileSystemMisc.CopyFileAsync(ZipPath, Path.Combine(targetFolderPath, GlobalInfo.LocalizationZipName));
    }
}
