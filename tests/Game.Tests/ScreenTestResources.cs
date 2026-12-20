using System.Runtime.CompilerServices;
using Game.MonoGame;

namespace Game.Tests;

/// <summary>Только для проверки ввода без окна. Вызывать Draw с этими объектами нельзя.</summary>
internal static class ScreenTestResources
{
    public static PixelCanvas CreateCanvas() =>
        (PixelCanvas)RuntimeHelpers.GetUninitializedObject(typeof(PixelCanvas));

    public static AssetCatalog CreateAssets() =>
        (AssetCatalog)RuntimeHelpers.GetUninitializedObject(typeof(AssetCatalog));
}
