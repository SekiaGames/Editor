using Godot;

namespace WorldEdit;

public static class Defs
{
    public static readonly (string Name, Color Color)[] GroundTextures =
    {
        ("草地", Color.FromHtml("475c2c")),
        ("深草", Color.FromHtml("384a24")),
        ("泥土", Color.FromHtml("736244")),
        ("岩石", Color.FromHtml("615c54")),
        ("粗草", Color.FromHtml("545733")),
        ("枯草", Color.FromHtml("786d45")),
        ("藤蔓", Color.FromHtml("3d5238")),
        ("疫病", Color.FromHtml("4c472c")),
    };

    public static readonly (string Name, Color Color)[] CliffTypes =
    {
        ("泥土悬崖", Color.FromHtml("6b6157")),
        ("草地悬崖", Color.FromHtml("4e5a33")),
        ("岩石悬崖", Color.FromHtml("5a5a5c")),
        ("城市悬崖", Color.FromHtml("6a6350")),
    };

    public static readonly string[] TriggerTree =
    {
        "地图初始化", "对战初始化", "近战 AI", "英雄复活", "物品掉落", "自定义脚本",
    };
}
