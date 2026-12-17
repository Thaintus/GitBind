using Avalonia.Media;

namespace GitBind.Desktop.Styles;

/// <summary>只读共享的线性图标。列表项只指定尺寸和颜色，不重复解析路径。</summary>
public static class Glyphs
{
    // 导航和项目类型
    public static Geometry Dashboard { get; } = Geometry.Parse(
        "M5,3 H9 Q10,3 10,4 V10 Q10,11 9,11 H4 Q3,11 3,10 V5 Q3,3 5,3 Z M15,3 H19 Q21,3 21,5 V7 Q21,8 20,8 H15 Q14,8 14,7 V4 Q14,3 15,3 Z M4,15 H9 Q10,15 10,16 V20 Q10,21 9,21 H5 Q3,21 3,19 V16 Q3,15 4,15 Z M15,12 H20 Q21,12 21,13 V19 Q21,21 19,21 H15 Q14,21 14,20 V13 Q14,12 15,12 Z");
    public static Geometry Account { get; } = Geometry.Parse(
        "M12,3 A4,4 0 1 1 12,11 A4,4 0 1 1 12,3 Z M4,21 V19.5 Q4,14.5 10,14.5 H14 Q20,14.5 20,19.5 V21");
    public static Geometry Platform { get; } = Geometry.Parse(
        "M12,2.5 A9.5,9.5 0 1 1 12,21.5 A9.5,9.5 0 1 1 12,2.5 Z M2.5,12 H21.5 M12,2.5 C6.2,7 6.2,17 12,21.5 C17.8,17 17.8,7 12,2.5 Z");
    public static Geometry Folder { get; } = Geometry.Parse(
        "M2.5,6 A2,2 0 0 1 4.5,4 H9 L12,7 H19.5 A2,2 0 0 1 21.5,9 V18 A2,2 0 0 1 19.5,20 H4.5 A2,2 0 0 1 2.5,18 Z M3,10.5 H21");
    public static Geometry Settings { get; } = Geometry.Parse(
        "M9.5,3 Q9.7,2 10.7,2 H13.3 Q14.3,2 14.5,3 L15,5 L17,6.2 L19,5.6 Q20,5.3 20.5,6.2 L21.8,8.5 Q22.3,9.4 21.6,10.1 L20,11.5 V13 L21.5,14.3 Q22.2,15 21.7,15.9 L20.4,18.1 Q19.9,18.9 19,18.6 L17,18 L15,19 L14.5,21 Q14.3,22 13.3,22 H10.7 Q9.7,22 9.5,21 L9,19 L7,18 L5,18.6 Q4.1,18.9 3.6,18.1 L2.3,15.9 Q1.8,15 2.5,14.3 L4,13 V11.5 L2.4,10.1 Q1.7,9.4 2.2,8.5 L3.5,6.2 Q4,5.3 5,5.6 L7,6.2 L9,5 Z M12,8.4 A3.6,3.6 0 1 1 12,15.6 A3.6,3.6 0 1 1 12,8.4 Z");
    public static Geometry Group { get; } = Geometry.Parse(
        "M2,7 L12,2.5 L22,7 L12,11.5 Z M2.5,12 L12,16.5 L21.5,12 M2.5,17 L12,21.5 L21.5,17");
    public static Geometry Repository { get; } = Geometry.Parse(
        "M4,18.5 V5.5 A2.5,2.5 0 0 1 6.5,3 H20 V21 H6.5 A2.5,2.5 0 0 1 6.5,16 H20 M9,3 V11 L12,9 L15,11 V3");

    // 新建、检索与列表操作
    public static Geometry AddAccount { get; } = Geometry.Parse(
        "M9,3 A4,4 0 1 1 9,11 A4,4 0 1 1 9,3 Z M2,21 V19.5 Q2,14.5 8,14.5 H10 Q16,14.5 16,19.5 V21 M19,7 V13 M16,10 H22");
    public static Geometry AddFolder { get; } = Geometry.Parse(
        "M2.5,6 A2,2 0 0 1 4.5,4 H9 L12,7 H19.5 A2,2 0 0 1 21.5,9 V18 A2,2 0 0 1 19.5,20 H4.5 A2,2 0 0 1 2.5,18 Z M12,10.5 V16.5 M9,13.5 H15");
    public static Geometry Clone { get; } = Geometry.Parse(
        "M6,8 V16 M6,16 C6,11 18,15 18,8 M6,2.5 A2.75,2.75 0 1 1 6,8 A2.75,2.75 0 1 1 6,2.5 Z M18,2.5 A2.75,2.75 0 1 1 18,8 A2.75,2.75 0 1 1 18,2.5 Z M6,16 A2.75,2.75 0 1 1 6,21.5 A2.75,2.75 0 1 1 6,16 Z");
    public static Geometry Plus { get; } = Geometry.Parse(
        "M12,3 V21 M3,12 H21");
    public static Geometry Search { get; } = Geometry.Parse(
        "M10.5,2.5 A8,8 0 1 1 10.5,18.5 A8,8 0 1 1 10.5,2.5 Z M16.3,16.3 L21.5,21.5");
    public static Geometry NoResults { get; } = Geometry.Parse(
        "M10.5,2.5 A8,8 0 1 1 10.5,18.5 A8,8 0 1 1 10.5,2.5 Z M16.3,16.3 L21.5,21.5 M7.5,10.5 H13.5");
    public static Geometry Close { get; } = Geometry.Parse(
        "M5,5 L19,19 M19,5 L5,19");
    public static Geometry Edit { get; } = Geometry.Parse(
        "M3,21 L4.3,15.6 L16.7,3.2 Q18.2,1.7 19.7,3.2 L20.8,4.3 Q22.3,5.8 20.8,7.3 L8.4,19.7 Z M14.6,5.4 L18.6,9.4");
    public static Geometry Trash { get; } = Geometry.Parse(
        "M3,6 H21 M9,6 V4 Q9,2.5 10.5,2.5 H13.5 Q15,2.5 15,4 V6 M5.5,6 L6.3,19.5 Q6.4,21 8,21 H16 Q17.6,21 17.7,19.5 L18.5,6 M10,10 V17 M14,10 V17");
    public static Geometry Remove { get; } = Geometry.Parse(
        "M12,2.5 A9.5,9.5 0 1 1 12,21.5 A9.5,9.5 0 1 1 12,2.5 Z M8,12 H16");

    // 仓库、远程与绑定
    public static Geometry Refresh { get; } = Geometry.Parse(
        "M21,8 A9.5,9.5 0 0 0 3,12 M21,3 V8 H16 M3,16 A9.5,9.5 0 0 0 21,12 M3,21 V16 H8");
    public static Geometry Restore { get; } = Geometry.Parse(
        "M3,4 V10 H9 M3.4,10 A9,9 0 1 1 5.1,17.8 M12,7 V12 L15.5,14");
    public static Geometry Pull { get; } = Geometry.Parse(
        "M20,4 L4,20 M4,10 V20 H14");
    public static Geometry OpenFolder { get; } = Geometry.Parse(
        "M2.5,18 V6 A2,2 0 0 1 4.5,4 H9 L12,7 H18 A2,2 0 0 1 20,9 V11 M4,20 H17 Q19,20 19.6,18 L22,11 H7 L4,20 Q2.5,20 2.5,18");
    public static Geometry Link { get; } = Geometry.Parse(
        "M9.5,14.5 L14.5,9.5 M8.5,10.5 L5.2,13.8 A4.25,4.25 0 1 0 11.2,19.8 L14.5,16.5 M15.5,13.5 L18.8,10.2 A4.25,4.25 0 1 0 12.8,4.2 L9.5,7.5");
    public static Geometry Unlink { get; } = Geometry.Parse(
        "M6,12 L4.5,13.5 A4.25,4.25 0 1 0 10.5,19.5 L12,18 M18,12 L19.5,10.5 A4.25,4.25 0 1 0 13.5,4.5 L12,6 M4,4 L20,20");
    public static Geometry Test { get; } = Geometry.Parse(
        "M12,2.5 L20.5,6 V11.5 Q20.5,18 12,22 Q3.5,18 3.5,11.5 V6 Z M8,12 L11,15 L16,9.5");

    // 状态和跳转
    public static Geometry Check { get; } = Geometry.Parse(
        "M3,12 L9,18 L21,5.5");
    public static Geometry Blocked { get; } = Geometry.Parse(
        "M12,2.5 A9.5,9.5 0 1 1 12,21.5 A9.5,9.5 0 1 1 12,2.5 Z M5.5,5.5 L18.5,18.5");
    public static Geometry Star { get; } = Geometry.Parse(
        "M12,2.2 L15,8.5 L21.9,9.5 L16.9,14.4 L18.1,21.3 L12,18 L5.9,21.3 L7.1,14.4 L2.1,9.5 L9,8.5 Z");
    public static Geometry ArrowRight { get; } = Geometry.Parse(
        "M3,12 H21 M14,5 L21,12 L14,19");
    public static Geometry ChevronRight { get; } = Geometry.Parse(
        "M9,5 L16,12 L9,19");

    // 表单和设置
    public static Geometry Identity { get; } = Geometry.Parse(
        "M4,4 H20 Q22,4 22,6 V18 Q22,20 20,20 H4 Q2,20 2,18 V6 Q2,4 4,4 Z M9,8 A2,2 0 1 1 9,12 A2,2 0 1 1 9,8 Z M5.5,16 Q9,12.5 12.5,16 M15,10 H18 M15,14 H18");
    public static Geometry Lock { get; } = Geometry.Parse(
        "M6,10 H18 Q20,10 20,12 V19 Q20,21 18,21 H6 Q4,21 4,19 V12 Q4,10 6,10 Z M7,10 V7 A5,5 0 0 1 17,7 V10 M12,14 V17");
    public static Geometry Key { get; } = Geometry.Parse(
        "M10,17 L7,17 L7,20 L3,20 L3,16 L10.2,8.8 A5.8,5.8 0 1 1 15.2,13.8 L12,17 Z M17,7 L17.1,7");
    public static Geometry Upload { get; } = Geometry.Parse(
        "M12,16 V3 M6.5,8.5 L12,3 L17.5,8.5 M3,15 V19 Q3,21 5,21 H19 Q21,21 21,19 V15");
    public static Geometry Sliders { get; } = Geometry.Parse(
        "M3,6 H7 M11,6 H21 M3,12 H14 M18,12 H21 M3,18 H9 M13,18 H21 M9,4 A2,2 0 1 1 9,8 A2,2 0 1 1 9,4 Z M16,10 A2,2 0 1 1 16,14 A2,2 0 1 1 16,10 Z M11,16 A2,2 0 1 1 11,20 A2,2 0 1 1 11,16 Z");
    public static Geometry Terminal { get; } = Geometry.Parse(
        "M4,5 L11,12 L4,19 M13,19 H21");
    public static Geometry Storage { get; } = Geometry.Parse(
        "M3.5,6 C3.5,1 20.5,1 20.5,6 C20.5,11 3.5,11 3.5,6 Z M3.5,6 V18 C3.5,23 20.5,23 20.5,18 V6 M3.5,12 C3.5,17 20.5,17 20.5,12");
    public static Geometry Copy { get; } = Geometry.Parse(
        "M10,9 H19 Q21,9 21,11 V19 Q21,21 19,21 H10 Q8,21 8,19 V11 Q8,9 10,9 Z M4,15 Q3,15 3,13 V5 Q3,3 5,3 H13 Q15,3 15,5");
    public static Geometry Info { get; } = Geometry.Parse(
        "M12,2.5 A9.5,9.5 0 1 1 12,21.5 A9.5,9.5 0 1 1 12,2.5 Z M12,11 V16 M12,7.5 V7.7");
    public static Geometry Warning { get; } = Geometry.Parse(
        "M10.3,4.5 Q12,1.5 13.7,4.5 L22,19 Q23,21 20.5,21 H3.5 Q1,21 2,19 Z M12,9 V13.5 M12,17 V17.2");

    // 排序菜单
    public static Geometry MoveFirst { get; } = Geometry.Parse("M4,3 H20 M12,21 V8 M6,14 L12,8 L18,14");
    public static Geometry MoveUp { get; } = Geometry.Parse("M12,21 V4 M5,11 L12,4 L19,11");
    public static Geometry MoveDown { get; } = Geometry.Parse("M12,3 V20 M5,13 L12,20 L19,13");
    public static Geometry MoveLast { get; } = Geometry.Parse("M4,21 H20 M12,3 V16 M6,10 L12,16 L18,10");

    // 原尺寸绘制的 8px 外链标记和 8×14px 拖动手柄
    public static Geometry ExternalLink { get; } = Geometry.Parse(
        "M0.5,7.5 L7.5,0.5 M2.5,0.5 H7.5 V5.5");
    public static Geometry Grip { get; } = Geometry.Parse(
        "M1,1 h0.1 M7,1 h0.1 M1,7 h0.1 M7,7 h0.1 M1,13 h0.1 M7,13 h0.1");
}
