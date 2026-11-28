using System.Windows.Media;
using YTLauncher.App.UI;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed class InstanceItem
{
    public InstanceItem(InstanceInfo info) => Info = info;

    public InstanceInfo Info { get; }

    public string Title => Info.Id;

    public ImageSource IconSource => IconCatalog.For(Info.Loader, Info.Id);

    public string Subtitle
    {
        get
        {
            var loader = string.IsNullOrEmpty(Info.Loader) ? "" : " · " + Info.Loader;
            return $"{Info.GameVersion}{loader}";
        }
    }

    public string Dir => Info.Dir;

    public string Stats =>
        $"模组 {Info.Mods} · 存档 {Info.Saves} · 资源包 {Info.ResourcePacks} · 光影 {Info.ShaderPacks}";
}
