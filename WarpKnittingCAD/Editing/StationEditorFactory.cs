using WarpKnittingCAD;

namespace WarpKnittingCAD.Editing
{
    /// <summary>
    /// 中转站编辑器工厂：全仓唯一的路A′/路B 分叉点（编译期 #if STATION_ROADB）。
    /// 默认构建（符号关）= 路A′ 模态沙盒（已实测、已备份）；开符号 = 路B 独立位图编辑器（spike，阶段1 落地）。
    /// 除本方法外，业务代码不得再判断走哪条路——调用方一律依赖 IStationEditor 接口。
    /// 符号定义临时加在 WarpKnittingCAD.csproj 的 Debug|x64 DefineConstants，spike 测完撤销；默认分支不含。
    /// </summary>
    internal static class StationEditorFactory
    {
        public static IStationEditor Create(MainWindow owner)
        {
#if STATION_ROADB
            // 阶段1 落地：return new RoadBEditor(owner);  // windows/StationBitmapEditorWindow 的编辑器宿主
            return new RoadBEditor(owner);
#else
            return new RoadASandboxEditor(owner);
#endif
        }
    }
}
