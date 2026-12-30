using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Extensions.FileSystemGlobbing.Internal;
using Org.BouncyCastle.Utilities.Encoders;
using SqlSugar.Extensions;
using WarpKnittingCAD.Model;
using WarpKnittingCAD.Model.Models;
using WarpKnittingCAD.pages;
using Path = System.Windows.Shapes.Path;


namespace WarpKnittingCAD
{
    // One drag snapshot. Never keep canvases or settings overrides here.
    // Paths are published only after any RT corrections have been applied.
    internal sealed class SimDrawInputs
    {
        // Only a tension gesture can reuse connectivity. The UI hands off
        // exclusive ownership after drawing and measurement have completed.
        internal bool CacheNetwork;
        internal FabricBedField FrontNetwork, BackNetwork;

        internal readonly Dictionary<int, (List<(int, int)>[] paths, List<(int, int)> basic, bool[] empty)> Bars =
            new Dictionary<int, (List<(int, int)>[], List<(int, int)>, bool[])>();
        private readonly Dictionary<string, MaterialCharacteristics> materials =
            new Dictionary<string, MaterialCharacteristics>();

        internal MaterialCharacteristics Material(MainWindow window, string name)
        {
            if (!materials.TryGetValue(name, out var value))
            {
                value = window._db.Queryable<MaterialCharacteristics>().First(a => a.MaterialName == name);
                materials.Add(name, value);
            }
            return value;
        }
    }

    public partial class ClsSimulation2D
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="w1">小头宽</param>
        /// <param name="w2">大头宽</param>
        /// <param name="h1">直段高</param>
        /// <param name="h2">弧段高</param>
        /// <returns></returns>
        public static string Path1_0(double w1, double w2, double h1, double h2)
        {
            return $" l {w1 - w2},{-h1} a {2 * w2},{4 * h2} 180 0 1 {2 * w2},0 l {w1 - w2} {h1} ";
        }
        public static string Path1_0B(double w1, double w2, double h1, double h2, double deta)
        {
            return $" l {w1 - w2 - deta},{-h1 + 0.2 * h1} a {2 * w2},{4 * h2} 180 0 1 {2 * w2},{-0.2 * h1} l {w1 - w2} {h1} ";
        }
        public static string Path0_1(double w1, double w2, double h1, double h2)
        {
            return $"  l {w2 - w1},{-h1} a {2 * w2},{4 * h2} 180 0 0 {-2 * w2},0 l {w2 - w1} {h1} ";//a {w1},{h2/4} 180 0 0 {w1},-0.5
        }
        //形变
        public static string Path0_1B(double w1, double w2, double h1, double h2, double deta)
        {
            return $"  l {w2 - w1 + deta},{-h1} a {2 * w2},{4 * h2} 180 0 0 {-2 * w2},0 l {w2 - w1} {h1} ";//a {w1},{h2/4} 180 0 0 {w1},-0.5
        }
        /// <summary>
        /// 重经0-2
        /// </summary>
        /// <param name="w1"></param>
        /// <param name="w2"></param>
        /// <param name="h1"></param>
        /// <param name="h2"></param>
        /// <param name="repeat">重经次数</param>
        /// <returns></returns>
        public static string Path0_2(double w1, double w2, double w3, double h1, double h2, int repeat = 1)
        {
            string path0 = $" l {w1},{-h1} a {2 * w2},{4 * h2} 180 0 0 {-2 * w2},0 l {w2 - w1} {h1} ";
            string path1 = $"a {2 * (w3 - 2 * w1)},{2 * h2} 180 0 1 {-(w3 - 2 * w1)},0 ";//类沉降弧
            string path = path0;
            for (int i = 0; i < repeat; i++)
            {
                path += path1 + path0;
            }
            return path;
        }
        public static string Path2_0(double w1, double w2, double w3, double h1, double h2, int repeat = 1)
        {
            string path0 = $" l {-w1},{-h1} a {2 * w2},{4 * h2} 180 0 1 {2 * w2},0 l {w1 - w2} {h1} ";
            string path1 = $"a {2 * (w3 - 2 * w1)},{2 * h2} 180 0 0 {w3 - 2 * w1},0 ";//类沉降弧
            string path = path0;
            for (int i = 0; i < repeat; i++)
            {
                path += path1 + path0;
            }
            return path;
        }
        /// <summary>
        /// 生成延展线
        /// </summary>
        /// <param name="w1"></param>
        /// <param name="w2"></param>
        /// <param name="h1"></param>
        /// <param name="h2"></param>
        /// <param name="i1">A/B中的A</param>
        /// <param name="i2">A/B中的B</param>
        /// <param name="offset">针距偏移</param>
        /// <param name="isRight"></param>       
        /// <returns></returns>
        public static string ExtendLine(double w1, double w2, double w3, double h1,
            double h2, int i1, int i2, int offset, bool isRight = true)
        {
            string path = "";
            if (isRight)//生成短弧
            {
                path += $" a {w1 / 2},{h2} 180 0 1 {-w1 / 2},0 ";
            }
            else
            {
                path += $" a {w1 / 2},{h2} 180 0 0 {w1 / 2},0 ";
            }
            //生成延展线
            //int sign = Math.Sign(offGrade) == 0 ? -1 : Math.Sign(offGrade);           
            double tempx = 0;// =2 * w3 * offset ;
            if (offset == 0)
            {
                if (i1 == i2)
                {
                    tempx = 0;
                }
                else
                {
                    tempx = Math.Sign(i1 - i2) * 1.5 * w1;
                }
                path += $" l {tempx},{-(h1 + h2 / 4)} ";
            }
            else
            {
                if (i1 == i2)
                {
                    tempx = -Math.Sign(offset) * 1.5 * w1 + Math.Sign(offset) * w3;
                }
                //if (Math.Abs(i1 - i2) == 1)
                //{
                //    tempx = (i1 - i2) * 1.5 * w1;                 
                //}
                if (Math.Abs(i1 - i2) >= 1)//多个针距
                {
                    // tempx = Math.Sign(i1 - i2) * 1.5 * w1 + Math.Sign(i1 - i2)*Math.Abs(offset) * w3;
                    if (isRight)
                    {
                        tempx = Math.Sign(offset) * (-1.5 * w1 + w3);
                    }
                    else
                    {
                        tempx = Math.Sign(offset) * (-0.5 * w1 + w3);
                    }
                }
                path += $" l {tempx},{-(h1 + h2 / 4)} ";
            }

            return path;
        }
        /// <summary>
        /// 生成延展线
        /// </summary>
        /// <param name="w1"></param>
        /// <param name="w2"></param>
        /// <param name="neddleDistacnce"></param>
        /// <param name="h1"></param>
        /// <param name="h2"></param>
        /// <param name="i1"></param>
        /// <param name="i2"></param>
        /// <param name="offset"></param>
        /// <param name="currentArrow">当前位置在中线左或右</param>
        /// <param name="nextArrow">下一个点位置在中线左或右</param>
        /// <param name="midLine">中线位置</param>
        /// <returns></returns>
        public static string ExtendLine(double BB, double BF, double neddleDistacnce, double NNB,
           double NNF, int i, string[] parts, int offset, bool currentArrow, bool nextArrow, bool nextNextRight)
        {
            int FB = int.Parse(parts[i].Split('-')[0]);
            int FF = int.Parse(parts[i].Split('-')[1]);
            string path = "";
            double h1 = 14;
            double tempx = 0;// =2 * w3 * offset ;
            if (FF == FB)
            {
                h1 = 0;
            }
            
            {
                if (currentArrow && nextArrow)
                {
                    if (BB == BF)//下一条为直线时
                    {
                        if (!nextNextRight)
                        {
                            if (NNB < BF)
                            {
                                tempx += neddleDistacnce * (offset + 0.75);
                            }
                            else
                            {
                                tempx += neddleDistacnce * offset;//顺逆
                            }
                        }
                        else
                        {
                            if (NNB == NNF) {
                                if (NNB < BF)
                                {
                                    tempx += neddleDistacnce * (offset + 0.75);
                                }
                                if (NNB == BF)
                                {
                                    if (offset != 0)
                                        tempx += neddleDistacnce * (FF - BB + 0.75);
                                }
                                if (NNB > BF)
                                {
                                    if (offset != 0)
                                        tempx += neddleDistacnce * offset;
                                }
                            }
                            else
                                tempx += neddleDistacnce * offset;//顺逆
                        }

                        #region 下一条是直线的话就直接把直线和延展线画好
                        path += $" l {tempx},{-(h1)} ";
                        path += $"l 0,{-14}";
                        tempx = 0;
                        double BF_NNB = BF - NNB;
                        if (NNB != BF)
                            if ((NNF == BF) || (NNF == NNB))
                                path += $" l {neddleDistacnce * (Math.Abs(BF_NNB) / BF_NNB) * (Math.Abs(BF_NNB) - 0.75)},{0} ";
                            else
                                path += $" l {neddleDistacnce * (Math.Abs(BF_NNB) / BF_NNB) * Math.Abs(BF_NNB)},{0} ";
                        if (NNB == NNF) {//当前第三条偏移也为直线时需查找第四条(即前一条偏移信息)做辅助才可知道直线往哪走
                            path += $"l 0,{-14}";
                            int offsetend = (int)NNF - int.Parse(parts[(i + 3) % parts.Length].Split('-')[0]);
                            bool NNNRight = int.Parse(parts[(i + 3) % parts.Length].Split('-')[0]) - int.Parse(parts[(i + 3) % parts.Length].Split('-')[1]) >= 0 ? true : false;
                            if (NNB < BF && offsetend != 0) {
                                if (NNNRight) {
                                    tempx += neddleDistacnce * (offsetend - 0.75);
                                }
                                else {
                                    tempx += neddleDistacnce * offsetend;
                                }
                            }
                            if (NNB >= BF && offsetend != 0)
                            {
                                if (NNNRight)
                                {
                                    tempx += neddleDistacnce * offsetend;
                                }
                                else
                                {
                                    tempx += neddleDistacnce * (offsetend - 0.75);
                                }
                            }
                            path += $" l {tempx},0";
                            if (int.Parse(parts[(i + 3) % parts.Length].Split('-')[0]) == int.Parse(parts[(i + 3) % parts.Length].Split('-')[1])) {
                                path += $" l 0 ,{-h1}";
                            }

                        }
                        #endregion
                    }
                    else //if(BB != BF && FF != FB)
                    {
                        tempx += neddleDistacnce * offset;
                        path += $" l {tempx},{-(h1)} ";
                    }
                    //if (!midLine) path += $" a {w1 / 2},{h2} 180 0 1 {w1 / 2},0 ";
                }
                else if (!currentArrow && nextArrow)//左，右圈逆时针逆时针
                {
                    if (BB == BF)//下一条为直线时
                    {
                        if (nextNextRight)
                        {
                            if (NNB > BF) {
                                tempx += neddleDistacnce * (offset - 0.75);
                            }
                            else
                                tempx += neddleDistacnce * offset;
                        }
                        else
                        {
                            if (NNB < BF) {
                                tempx += neddleDistacnce * offset;
                            }
                            else
                                tempx += neddleDistacnce * (offset - 0.75);
                        }
                        path += $" l {tempx},{-(h1)} ";
                        path += $"l 0,{-h1}";
                        //path += $" l {(NNB - (BF+1)) * neddleDistacnce * 0.25},{0} ";
                        double BF_NNB = BF - NNB;
                        if (NNB != BF)
                            if ((NNF == BF))
                                path += $" l {neddleDistacnce * (Math.Abs(BF_NNB) / BF_NNB) * (Math.Abs(BF_NNB) - 0.75)},{0} ";
                            else
                                path += $" l {neddleDistacnce * (Math.Abs(BF_NNB) / BF_NNB) * Math.Abs(BF_NNB)},{0} ";
                    }
                    else {
                        tempx += neddleDistacnce * (offset - 0.75);
                        path += $" l {tempx},{-(h1)} ";
                    }
                    
                    //if (!midLine) path += $" a {w1 / 2},{h2} 180 0 1 {-w1 / 2},0 ";
                }
                else if (currentArrow && !nextArrow)//右，左，圈顺时针顺时针
                {
                    if (FB == FF) {
                        if (FF <= BF)
                        {
                            tempx += neddleDistacnce * (offset + 0.75);
                        }
                        else
                        {
                            tempx += neddleDistacnce * offset;
                        }
                    }
                    else
                        tempx += neddleDistacnce * (offset + 0.75);
                    path += $" l {tempx},{-(h1)} ";
                    //if (!midLine) path += $" a {w1 / 2},{h2} 180 0 0 {-w1 / 2},0 ";
                }
                else//左，左圈逆顺
                {
                    tempx += neddleDistacnce * offset;
                    path += $" l {tempx},{-(h1)} ";
                    //if (!midLine) path += $" a {w1 / 2},{h2} 180 0 1 {-w1 / 2},0 ";
                }
            }
            return path;
        }


        public static string ExtendLine(int FB, int FF, double needleDistance, int i, string[] parts, int offset, string shiftX, double h1, out string directionNext, bool isLeftUp)
        {//此方法为使用当前偏移终点连接下一偏移的起点
            string path = "", directionF = "";
            double tempx = 0;
            directionNext = "";//下一个偏移的起点是在数字的左边还是右边
            int localCation = FF;
            directionF = FB > FF ? "left" : "right";//当前偏移值的终点在数字的左边还是右边
            if (isLeftUp)
            {
                directionF = FB < FF ? "left" : "right";//当前偏移值的终点在数字的左边还是右边
            }
            if (FF == FB) {
                directionF = shiftX;//当遇到直线时当前的终点位置直接使用上一次的位置(使用out string directionNext 将值传出然后在下一偏移进入时传给shiftx)
            }
            //string directionNext = "";
            int BB = int.Parse(parts[(i + 1) % parts.Length].Split('-')[0]);
            int BF = int.Parse(parts[(i + 1) % parts.Length].Split('-')[1]);
            for (int current_i = i + 1; current_i < i + parts.Length + 1; current_i++) {

                int current_B = int.Parse(parts[current_i % parts.Length].Split('-')[0]);
                int current_F = int.Parse(parts[current_i % parts.Length].Split('-')[1]);

                if (BB < current_B || BB < current_F) {//循环找到下一个有偏移的B值，首次遇到的所有值当中有大于BB的即为left
                    directionNext = "left";
                    if (isLeftUp)
                    {
                        directionNext = "right";
                    }
                    break;
                }
                if (BB > current_B || BB > current_F)
                {//循环找到下一个有偏移的B值，首次遇到的所有值当中有小于于BB的即为right
                    directionNext = "right";
                    if (isLeftUp)
                    {
                        directionNext = "left";
                    }
                    break;
                }
            }
            if (directionF == "left") {
                if (directionNext == "left") {
                    tempx = offset * needleDistance;
                }
                if (directionNext == "right")
                {
                    tempx = (offset + 0.75) * needleDistance;
                }
            }
            if (directionF == "right")
            {
                if (directionNext == "left")
                {
                    tempx = (offset - 0.75) * needleDistance;
                }
                if (directionNext == "right")
                {
                    tempx = offset * needleDistance;
                }
            }

            if (FB == FF && i != 0)
            {//当i不为0且FB==FF时需要画竖线，然后在接入下一偏移量(i为0时已在设置起点的时候加入竖线)
                path += $" l {0},{-(h1-7)} ";
                path += $" l {tempx},{-(7)} ";
            }
            else if (FB == FF && i == 0)
            {
                //if (tempx != 0)
                {
                    path += $" l {tempx},-7 ";
                }
            }
            else
            {
                path += $" l {tempx},{-(h1 - 7)} ";
                path += $" l {0},{-(7)} ";
            }
            return path;
        }

        public static string ExtendLine(double w1, double h2, string position, bool isRight = true)
        {
            string path = "";
            if (isRight)//生成短弧
            {
                path += $" a {w1 / 2},{h2} 180 0 1 {-w1 / 2},0 ";
            }
            else
            {
                path += $" a {w1 / 2},{h2} 180 0 0 {w1 / 2},0 ";
            }
            //生成延展线       
            path += $" L {position} ";
            return path;
        }
        /// <summary>
        /// 返回A-B中的最大值
        /// </summary>
        /// <param name="part"></param>
        /// <returns></returns>
        public static int MaxValue(string part)
        {
            string[] parts = part.Split('-');
            if (parts.Length < 2)
            {
#if DEBUG
                Debug.Write("数码格式错误：" + part);
#endif
                return -1;
            }
            return Math.Max(int.Parse(parts[0]), int.Parse(parts[1]));
        }
        /// <summary>
        /// 反回第i个针的绝对坐标X
        /// </summary>
        /// <param name="originX"></param>       
        /// <param name="i">i个针位置从0开始</param>
        /// <param name="w">针距</param>
        /// <param name="firstArrow">起始位置方向默认右true</param>
        /// <param name="nextArrow">下一个点位置方向，true表示右默认左fasle</param>
        /// <param name="w1">底部半宽</param>
        /// <returns></returns>
        public static string GetAbsPositionX(double originX, int i, double w1, double niddleDistance, bool firstArrow = true, bool nextArrow = false)
        {
            double tempx = originX + i * niddleDistance;
            if (firstArrow && nextArrow)
            {
                tempx += 0.5 * w1;
            }
            else if (!firstArrow && !nextArrow)
            {
                tempx -= 0.5 * w1;
            }
            //else if (!firstArrow && nextArrow)
            //{
            //    tempx +=1.5* w1 ;
            //}
            //else
            //{
            //    tempx -=1.5* w1 ;
            //}
            return $"{tempx}";
        }
        /// <summary>
        /// 反回第i个针的绝对坐标Y
        /// </summary>
        /// <param name="originY">初始Y</param>
        /// <param name="i">第i个行</param>
        /// <param name="h1">起圈高度</param>
        /// <param name="h2">圈高</param>
        /// <returns></returns>
        public static string GetAbsPositionY(double originY, int i, double h1, double h2)
        {
            return $"{originY - i * (h1 + 0.5 * h2)}";
        }
        /// <summary>
        /// 返回第i个针的开始位置
        /// </summary>
        /// <param name="x0">开始</param>
        /// <param name="x1">结束</param>
        /// <returns></returns>
        public static int judgeNiddlePositionStart(int x0, int x1)
        {
            if (Math.Abs(x0 - x1) > 1)//重经
            {
                if (x0 > x1)
                {
                    return x0 - 1;
                }
                else
                {
                    return x0;
                }
            }
            // 计算两数之和
            int sum = x0 + x1;
            // 结果为和除以2向下取整
            return sum / 2;
        }
        public static int judgeNiddlePositionEnd(int x0, int x1)
        {
            if (Math.Abs(x0 - x1) > 1)//重经
            {
                if (x1 > x0)
                {
                    return x1 - 1;
                }
                else
                {
                    return x1;
                }
            }
            // 计算两数之和
            int sum = x0 + x1;
            // 结果为和除以2向下取整
            return sum / 2;
        }


        #region 汇总2D仿真
        /// <summary>
        /// 绘制2D图形，包含穿纱情况
        /// </summary>
        /// <param name="mainCanvas">画布</param>
        /// <param name="w1">底部宽</param>
        /// <param name="w2">最宽处宽</param>
        /// <param name="h1">下部高，最宽处到底部</param>
        /// <param name="h2">上部高，最宽处到顶部</param>
        /// <param name="limitRightFoot">右下点</param>
        /// <param name="limitLeftTop">左顶点</param>
        /// <param name="connectLst">链块信息</param>
        /// <param name="isNeedleFore">是否前针床</param>
        /// <param name="currentBasicPath">基本组织信息</param>用于判断链块是否为提花组织(前针床为1-1或2-2)且connectLst成圈
        /// <param name="isShowFront">是否显示前面</param>
        /// /// <param name="JacParameInformation">仿真参数信息</param>
        /// <param name="JacParameShow">V点和线圈子贾卡是否显示</param>
        /// <param name="emptyColumns">逐列空穿标记（索引为左起实际列号），true表示该列无纱不画；null或越界视为不空穿</param>
        public async Task Simulation2DDrawCS(
            Canvas mainCanvas,
            double w1, double w2,
            double h1,
            Point limitRightFoot,
            Point limitLeftTop,
            List<(int, int)>[] connectLst,
            List<(int, int)> currentBasicPath,
            Canvas canvasV,
            bool isShowFront,
            List<(bool, bool, bool, bool, string)> JacParameInformation,
            List<(bool, bool, bool, bool, bool, bool)> JacParameShow,
            bool[] emptyColumns = null,
            bool threeStation = false
            )
        {
            var batch = new FabricDrawBatch();
            QueueSimulation2D(batch, true, mainCanvas, w1, w2, h1, limitRightFoot, limitLeftTop,
                connectLst, currentBasicPath, canvasV, isShowFront, JacParameInformation, JacParameShow,
                emptyColumns, threeStation);
            await batch.RunAsync();
        }

        // Apply after H/T and RT. F takes pairs 1,3,... and B takes 2,4,...,
        // including no-overlap pairs so course numbers and float supports stay aligned.
        internal static List<(int start, int end)> SelectBedLaps(List<(int start, int end)> path, bool front)
        {
            if (path == null) return null;
            var result = new List<(int, int)>((path.Count + 1) / 2);
            for (int i = front ? 0 : 1; i < path.Count; i += 2)
                result.Add(path[i]);
            return result;
        }

        internal void QueueSimulation2D(FabricDrawBatch batch, bool visible,
            Canvas mainCanvas,
            double w1, double w2,
            double h1,
            Point limitRightFoot,
            Point limitLeftTop,
            List<(int, int)>[] connectLst,
            List<(int, int)> currentBasicPath,
            Canvas canvasV,
            bool isShowFront,
            List<(bool, bool, bool, bool, string)> JacParameInformation,
            List<(bool, bool, bool, bool, bool, bool)> JacParameShow,
            bool[] emptyColumns = null,
            bool threeStation = false, int machineIndex = 0, int[] jacLayers = null
            )
        {
            // 定义一个唯一的标记，确保它不会出现在原始字符串中
            //string uniqueMarker = "___";
            // 使用正则表达式替换连续的 '/' 为唯一标记
            MainWindow mainWindow = Application.Current.MainWindow as MainWindow;
            mainWindow.pbMain.Value = 0;
            // 纵向除数必须在 UI 线程先取好，再带进下面的 Task.Run/Parallel：
            // Application.Current 是 DispatcherObject，后台线程读它会抛 InvalidOperationException（2026-11-23 实测弹"用户未处理的异常"）。
            // designRowCourse 是普通 int 字段，UI 线程读一次即可；取不到主窗口回退 2 = 旧写死值，F=2 逐位不变。
            int rowDiv = mainWindow?.designRowCourse ?? 2;
            //MainWindowModel viewModel = new MainWindowModel();     //model类
            //viewModel.StatusPrompt = $"初始化中...";
            List<(int, int)>[] connectLstsplit = new List<(int, int)>[(int)(limitRightFoot.X - limitLeftTop.X)];
            string MaterialName1 = "";
            string MaterialName2 = "";
            string MaterialName3 = "";
            double strokeThicknessM1 = 0.03;//
            double strokeThicknessM2 = 0.03;//
            double strokeThicknessM3 = 0.03;//
            // 原料张力（0..1）：原 ENABLE_TENSION 编译开关已移除，改由运行时开关 SimTensionEnabled 控制
            double tensionM1 = 0.1;   // 原料张力（控制线圈弧度与外鼓）
            double tensionM2 = 0.1;
            double tensionM3 = 0.1;
            string MaterialName(string bar)
            {
                foreach (System.Data.DataRow row in mainWindow.DrawingInTable.Rows)
                {
                    if (string.Equals(row[0].ToString(), bar, StringComparison.OrdinalIgnoreCase))
                        return Regex.Match(row[1].ToString(), @"[a-zA-Z]").Value;
                }
                return "";
            }
            string barName = mainCanvas.Name;
            bool firstSlot = threeStation || (((int)limitLeftTop.X % 2 == 0) == mainWindow.jacFirstColumnUseBar1);
            if (barName.StartsWith("JB"))
            {
                // M1/M2 are relative columns in the two-station renderer.
                MaterialName1 = MaterialName(barName + (firstSlot ? ".1" : ".2"));
                MaterialName2 = MaterialName(barName + (firstSlot ? ".2" : ".1"));
                if (threeStation) MaterialName3 = MaterialName(barName + ".3");
            }
            else
            {
                MaterialName1 = MaterialName2 = MaterialName(barName);
            }
            var materias = batch.Inputs.Material(mainWindow, MaterialName1);
            // 原料可能为空名/不在特性表（如画布无对应穿纱行），First 返回 null；与下方 M3 分支同口径判空，查不到则保留默认 0.03，不抛 NRE
            if (materias != null)
            {
                strokeThicknessM1 = materias.MaterialFineness / 1000;
                tensionM1 = materias.MaterialTension;
            }
            string spec1 = materias?.MaterialSpecifications;
            materias = batch.Inputs.Material(mainWindow, MaterialName2);
            string spec2 = materias?.MaterialSpecifications;
            string spec3 = spec2;
            if (materias != null)
            {
                strokeThicknessM2 = materias.MaterialFineness / 1000;
                tensionM2 = materias.MaterialTension;
            }
            SolidColorBrush M1 = new SolidColorBrush(MaterialColor(batch.Inputs.Material(mainWindow, MaterialName1)));
            SolidColorBrush M2 = new SolidColorBrush(MaterialColor(batch.Inputs.Material(mainWindow, MaterialName2)));
            M1.Freeze();  //冻结后跨线程安全复用，且渲染效率更高
            M2.Freeze();
            SolidColorBrush M3 = M2;    //三工位第三把原料色；非三工位或无.3行时回退复用M2
            if (threeStation && !string.IsNullOrEmpty(MaterialName3))
            {
                var materias3 = batch.Inputs.Material(mainWindow, MaterialName3);
                if (materias3 != null)
                {
                    strokeThicknessM3 = materias3.MaterialFineness / 1000;
                    tensionM3 = materias3.MaterialTension;
                    spec3 = materias3.MaterialSpecifications;
                }
                M3 = new SolidColorBrush(MaterialColor(batch.Inputs.Material(mainWindow, MaterialName3)));
                M3.Freeze();
            }
            //char cM1 = MaterialName1[0];
            //char cM2 = MaterialName2[0];//两个比大小，大的为.2贾，小的为.1贾  ---左起直接按照M1-.1,M2-.2,M3-.3
           
            /**
             * M1为从左边算起的第一列原料颜色不是第一把贾卡的颜色(分左起右起及局部区域仿真需做相应转化否则贾卡对应不上颜料)-->后面循环方便取用
             * **/
            int len = (int)(limitRightFoot.X - limitLeftTop.X);
            var strands = new YarnLayers[len];
            // A crop is not itself a repeat. Do not wrap an arbitrary viewport.
            bool wrapX = batch.HorizontalRepeat && len > 0 && limitLeftTop.X == 0
                && limitRightFoot.X == mainWindow.totalBmpWidth;
            var copies = wrapX ? new List<YarnLayers>[len] : null;
            string CanvasName = mainCanvas.Name.Substring(0,2);
            //该列空穿（导纱针梳栉对应列无纱）时整列不画
            bool IsEmptySimColumn(int col) => emptyColumns != null && col >= 0 && col < emptyColumns.Length && emptyColumns[col];
            // Resolve physical bar names before dispatching workers. Two-station M1
            // depends on crop origin and threading direction; M3 uses absolute columns.
            bool jac = CanvasName == "JB";
            var bars = new SimBar[3];
            void Resolve(int index, string suffix, string material, ref double tension,
                ref double thickness, ref SolidColorBrush brush)
            {
                var bar = mainWindow.SimParams.Resolve(barName + suffix, material, tension, brush.Color);
                bar.Apply(ref tension, ref thickness, ref brush);
                bars[index] = bar;
            }
            Resolve(0, !jac ? "" : firstSlot ? ".1" : ".2", MaterialName1, ref tensionM1, ref strokeThicknessM1, ref M1);
            if (jac)
                Resolve(1, firstSlot ? ".2" : ".1", MaterialName2, ref tensionM2, ref strokeThicknessM2, ref M2);
            if (jac && threeStation)
                Resolve(2, ".3", MaterialName3, ref tensionM3, ref strokeThicknessM3, ref M3);
            // The stations of one Jacquard bar share a physical drawing plane.
            // Keep station IDs for materials, threading and the existing solver.
            int drawingPlane = jac && jacLayers != null && jacLayers[0] >= 0 ? jacLayers[0] : machineIndex;
            int MachineIndex(int slot) => jacLayers == null ? machineIndex :
                jacLayers[!threeStation && !firstSlot ? 1 - slot : slot];
            var diameters = new[] { strokeThicknessM1, strokeThicknessM2, strokeThicknessM3 };
            var tensions = new[] { tensionM1, tensionM2, tensionM3 };
            var include = bars.Select(bar => bar != null && bar.Force).ToArray();
            var displayed = bars.Select(bar => bar != null && bar.Visible).ToArray();
            int Slot(int col) => !jac ? 0 : threeStation ? (col + (int)limitLeftTop.X) % 3 : col % 2;
            var field = isShowFront ? batch.Front : batch.Back;
            bool periodic = limitLeftTop.Y == 0 && limitRightFoot.Y == mainWindow.totalBmpHeight;
            double courseHeight = (mainWindow.horDensity > 0 ? mainWindow.horDensity : 16d)
                / (mainWindow.verDensity > 0 ? mainWindow.verDensity : 18d);
            bool ground = CanvasName == "GB";
            bool splitGroundBeds = ground && mainWindow.needleBedNum == Global_BTYPE.BTYPE_DNB
                && (mainWindow.jacFabricInfo == "2*2" || mainWindow.jacFabricInfo == "2*4" || !mainWindow.useSingleBedRows);
            bool splitJacBeds = mainWindow.jacFabricInfo == "2*2" || mainWindow.jacFabricInfo == "2*4";
            bool splitPairs = ground ? splitGroundBeds : splitJacBeds;
            batch.Prepare.Add(() =>
            {
                field.RepeatWidth = wrapX ? len : 0;
                field.SetLoopDimensions(w1, w2, h1, rowDiv);
                List<(int, int)> previousPath = null, previousLaps = null;
                for (int j = 0; j < len; j++)
                {
                    int col = j + (int)limitLeftTop.X;
                    if (!IsEmptySimColumn(col) || connectLst[col] == null) continue;
                    var path = connectLst[col];
                    // Ground columns usually share one immutable sequence.
                    var laps = previousLaps;
                    if (!ReferenceEquals(path, previousPath))
                    {
                        laps = splitPairs ? SelectBedLaps(path, isShowFront) : path;
                        previousPath = path;
                        previousLaps = laps;
                    }
                    connectLstsplit[j] = laps;
                    int slot = Slot(j);
                    field.CourseBottom = limitLeftTop.Y + laps.Count / (double)rowDiv;
                    field.RegisterYarn(j, laps, MachineIndex(slot), diameters[slot], courseHeight, periodic, batch.Enabled && include[slot]);
                    field.YarnRadius = .5 * diameters[slot];
                    field.PrepareYarn(j, laps, tensions[slot], courseHeight, periodic,
                        splitPairs ? path : null, isShowFront, batch.Enabled && include[slot]);
                    if (jac) field.Floats(j, laps)?.AlignJacGuide(laps);
                }
            });
            if (!visible) return;
            if (batch.Compose.Count == 0)
            {
                batch.View.AttachTo(mainCanvas, limitLeftTop.Y, wrapX ? len : 0);
            }
            batch.Draw.Add(DrawPreparedAsync);
            // Register in machine order before asynchronous geometry generation starts.
            batch.Compose.Add(scene =>
            {
                var surfaces = new[] {
                    new YarnSurface(spec1, M1.Color, strokeThicknessM1),
                    new YarnSurface(spec2, M2.Color, strokeThicknessM2),
                    new YarnSurface(spec3, M3.Color, strokeThicknessM3)
                };
#if ENABLE_DEBUG
                bool traceGround = ground && !field.QuickPreview;
#endif
                for (int col = 0; col < len; col++)
                {
                    if (strands[col] == null) continue;
#if ENABLE_DEBUG
                    if (traceGround)
                    {
                        traceGround = false;
                        try
                        {
                            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZKCAD", "Logs");
                            System.IO.Directory.CreateDirectory(folder);
                            string sample = string.Join("/", connectLstsplit[col].Take(8).Select(p => $"{p.Item1}-{p.Item2}"));
                            System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "Sim2D-bed.log"),
                                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {barName} bed={(isShowFront ? "F" : "B")} paired={splitPairs} color={M1.Color} laps={sample}\n");
                        }
                        catch (System.IO.IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
#endif
                    int slot = 0;
                    if (!ground)
                    {
                        slot = Slot(col);
                        var shown = JacParameShow[0];
                        bool enabled = slot == 0 ? shown.Item1 : slot == 1 ? shown.Item2 : shown.Item3;
                        var info = JacParameInformation[0];
                        if (!enabled || !(isShowFront ? info.Item1 : info.Item2)) continue;
                    }
                    scene.AddBar(strands[col], surfaces[slot], isShowFront, drawingPlane);
                    if (copies?[col] != null)
                        foreach (var copy in copies[col])
                            scene.AddBar(copy, surfaces[slot], isShowFront, drawingPlane);
                }
            });

            async Task DrawPreparedAsync()
            {
                // V 点独立于线圈开关。按本次任务的针床及实际工位筛选，颜色仍取局部槽位。
                var showMarks = new bool[3];
                if (jac && (isShowFront ? JacParameInformation[0].Item3 : JacParameInformation[0].Item4))
                {
                    var shown = JacParameShow[0];
                    for (int slot = 0; slot < (threeStation ? 3 : 2); slot++)
                    {
                        int station = !threeStation && !firstSlot ? 1 - slot : slot;
                        bool enabled = station == 0 ? shown.Item4 : station == 1 ? shown.Item5 : shown.Item6;
                        if (!enabled || !displayed[slot]) continue;
                        showMarks[slot] = true;
                    }
                }
                await Task.Run(() =>
                {
                    Parallel.ForEach(Partitioner.Create(0, len), batch.PathOptions, (H) =>
                    {
                        using var worker = batch.EnterPathWorker();
                        for (int j = H.Item1; j < H.Item2; j++)
                        //for (int j = 0; j < len; j++)
                        {
                            if (!displayed[Slot(j)] || connectLstsplit[j] == null || connectLstsplit[j].Count == 0) //空穿列不画纱线也不产生V点
                            {
                                continue;
                            }
                            // 以本列拆床后的垫纱为准，不能用最后一列的基本组织过滤整把。
                            int slot = Slot(j);
                            strands[j] = new YarnLayers
                            {
                                MachineIndex = MachineIndex(slot),
                                Screen = batch.NewScreen(),
                                VMarks = showMarks[slot] ? new StreamGeometry() : null
                            };
                            CreateOneJacCombRight(w1, w2, h1, connectLstsplit[j], j,
                                limitLeftTop, limitRightFoot, rowDiv, field, periodic, strands[j]);
                            if (!wrapX) continue;
                            // Only draw neighbour images whose actual path reaches
                            // the visible repeat. They never register a second load.
                            Rect bounds = strands[j].PathBounds(YarnPart.Underlap);
                            bounds.Union(strands[j].PathBounds(YarnPart.Legs));
                            bounds.Union(strands[j].PathBounds(YarnPart.Crown));
                            bounds.Union(strands[j].PathBounds(YarnPart.InterlockedCrown));
                            bounds.Union(strands[j].PathBounds(YarnPart.HeldFloat));
                            if (bounds.IsEmpty) continue;
                            bounds.Inflate(4 * diameters[slot], 0);
                            int first = (int)Math.Ceiling((-YarnView.RepeatOrigin - bounds.Right) / len);
                            int last = (int)Math.Floor((len - YarnView.RepeatOrigin - bounds.Left) / len);
                            for (int repeat = first; repeat <= last; repeat++)
                            {
                                if (repeat == 0) continue;
                                var copy = new YarnLayers { MachineIndex = strands[j].MachineIndex, Screen = batch.NewScreen() };
                                CreateOneJacCombRight(w1, w2, h1, connectLstsplit[j], j + repeat * len,
                                    limitLeftTop, limitRightFoot, rowDiv, field, periodic, copy);
                                if (copies[j] == null) copies[j] = new List<YarnLayers>();
                                copies[j].Add(copy);
                            }
                        }
                    });
                });

                if (len > 0) mainWindow.BtnStart_Click(len - 1, len);

                // YarnView cancels the crop Y offset. canvasV has only the page offset.
                double left = limitLeftTop.X + YarnView.LeftOrigin(wrapX ? len : 0);
                for (int slot = 0; slot < showMarks.Length; slot++)
                {
                    if (!showMarks[slot]) continue;
                    var brush = GetfullyopaqueColor(slot == 0 ? M1 : slot == 1 ? M2 : M3);
                    for (int j = 0; j < len; j++)
                    {
                        var marks = strands[j]?.VMarks;
                        if (marks == null || Slot(j) != slot || marks.IsEmpty()) continue;
                        var path = new Path { Data = marks, Stroke = brush, StrokeThickness = diameters[slot] * 2 };
                        Canvas.SetLeft(path,left);
                        canvasV.Children.Add(path);
                    }
                }
            }
        }

        // 一行基线顶点：预计算趟与绘制趟共用，保证坐标逐位一致（θ=0 时完全等于基线）。
        private struct RowVerts
        {
            public double y;              // 本行顶端 y
            public int x1, x2, nextXRight;
            public double xbf;            // xBeginLFlip
            public double anchorX;        // P1 交叉/钩点 x＝旋转圆心
            public bool skipP1;           // vIndex==0 → 不画到 P1 的连线
        }

        // 纯函数：按列复算所有行基线顶点（含 xEndL/nextXRight 跨行状态），只算不画。
        private List<RowVerts> ComputeColumnVertices(double w1, double w2, double h1, List<(int start, int end)> xlist, int location_i, Point limitLeftTop, int rowDiv)
        {
            double xradius = w2;
            double xEndL = 0;             //承接上方的弧终点
            int nextXRight = 1;
            var list = new List<RowVerts>(xlist.Count + 1);
            for (int index = 0; index <= xlist.Count; index++)  //所有行（末尾为首尾循环行）
            {
                int x1, x2;
                if (index < xlist.Count) { x1 = xlist[index].start; x2 = xlist[index].end; }
                else { x1 = xlist[0].start; x2 = xlist[0].end; }
                double y = (xlist.Count + limitLeftTop.Y * rowDiv - index) / rowDiv;
                if (x1 < x2) { xEndL = x1 + 1 - xradius; nextXRight = -1; }
                else if (x1 > x2) { xEndL = x1 + xradius; nextXRight = 1; }
                else
                {
                    int current = index > 0 ? index : xlist.Count;
                    if (x1 < xlist[current - 1].end) xEndL = x1 - xradius + 1 - nextXRight * w1;
                    else if (x1 > xlist[current - 1].end) xEndL = x1 + xradius - nextXRight * w1;
                    else { if (index == 0) xEndL = Math.Abs(xlist[current - 1].end * 2 - 1) - nextXRight * w1; }
                }
                double xbf = location_i - xEndL + 1;
                double anchorX = xbf + nextXRight * w1;   // P1 交叉顶点
                int vIndex = (index == xlist.Count - 1) ? -1 : index;
                list.Add(new RowVerts { y = y, x1 = x1, x2 = x2, nextXRight = nextXRight, xbf = xbf, anchorX = anchorX, skipP1 = (vIndex == 0) });
            }
            return list;
        }

        internal const double LoopLegTiltKeep = 0.8;

        // Shared by the WPF path and the length solver (design coordinates).
        internal static Size CrownRadii(double chord, double rx, double ry, double rounding,
            double crown)
        {
            var radii = new Size(rx, ry);
            if (rounding > 0 && radii.Width > 0 && radii.Height > 0)
            {
                double half = Math.Abs(chord) * .5;
                double sin0 = Math.Min(1, half / radii.Width);
                double cos0 = Math.Sqrt(1 - sin0 * sin0);
                double cos = cos0 * (1 - rounding);
                double rise = radii.Height * (1 - cos0) * crown;
                if (rise > 1e-9)
                {
                    radii = new Size(half / Math.Sqrt(1 - cos * cos), rise / (1 - cos));
                }
            }
            return radii;
        }

        // Crown rounding is driven by axial stretch or seating. Under load
        // nesting still lifts the head but must not bend the column sideways.
        internal static double LegWrap(double width, double wrap, double rounding) =>
            rounding > 0 ? 0 : Math.Min(.3 * width, wrap);

        // Only slack legs use a curved shoulder.
        internal const double StraightFraction = .70, JoinBow = .21;
        internal static Point LegControls(Point foot, Point shoulder, double bow,
            out Point control1, out Point control2)
        {
            Vector chord = shoulder - foot;
            Point join = foot + StraightFraction * chord;
            // A lateral load changes the direction of the whole straight section.
            join.X += JoinBow * bow;
            control1 = join + (join - foot) * ((1 - StraightFraction) / (3 * StraightFraction));
            control2 = shoulder - (shoulder - join) / 3;
            return join;
        }

        // Ease only the underlap. Keep the two foot anchors, straight shanks and
        // middle of the bridge fixed, even when the yarn changes drawing layer.
        private static void DrawFootBridge(YarnPathWriter ctx, Point previousShoulder,
            Point exit, Point entry, Point shoulder, double pitch, int rowDiv,
            YarnPathWriter distant, PreviewLines preview)
        {
            double scale = pitch * rowDiv;
            Vector Physical(Vector v) => new Vector(v.X, v.Y * scale);
            Vector Screen(Vector v) => new Vector(v.X, v.Y / scale);
            Vector bridge = Physical(entry - exit);
            double length = bridge.Length;
            if (length < 1e-7)
            {
                ctx.LineTo(entry, true, false);
                distant?.LineTo(entry, true, false);
                return;
            }
            bridge /= length;
            // Fade out on near-vertical returns to avoid a cusp or retracing the yarn.
            double trim = Math.Min(.23 * pitch, .28 * length);
            Vector Handle(Vector tangent)
            {
                double leg = tangent.Length;
                if (leg < 1e-7) return default;
                tangent /= leg;
                double turn = Math.Abs(Vector.CrossProduct(tangent, bridge));
                return Screen(tangent * (Math.Min(.46 * trim, .12 * leg) * turn));
            }
            Vector start = Handle(Physical(exit - previousShoulder));
            Vector end = Handle(Physical(shoulder - entry));
            Vector along = Screen(bridge * trim);
            // Only one control point of either cubic is off the chord.
            // Its Bernstein weight is at most 4/9. Keep larger bends unchanged.
            bool first = start.LengthSquared > 1e-14, last = end.LengthSquared > 1e-14;
            if (distant != null && (first || last) &&
                preview.Accept(Math.Max(start.Length,end.Length) * (4.0/9), (first ? 1 : 0) + (last ? 1 : 0)))
            {
                distant.LineTo(entry,true,false);
                distant = null;
            }
            if (first)
            {
                ctx.BezierTo(exit + start, exit + .50 * along, exit + along, true, true);
                distant?.BezierTo(exit + start, exit + .50 * along, exit + along, true, true);
            }
            if (last)
            {
                distant?.LineTo(entry - along,true,true);
                distant?.BezierTo(entry - .50 * along,entry - end,entry,true,true);
                ctx.LineTo(entry - along, true, true);
                ctx.BezierTo(entry - .50 * along, entry - end, entry, true, true);
            }
            else
            {
                ctx.LineTo(entry, true, false);
                distant?.LineTo(entry,true,false);
            }
        }

        private static void PreviewLeg(YarnPathWriter dc, PreviewLines preview,
            Point foot, Point shoulder, double bow, bool reverse)
        {
            dc.BeginFigure(reverse ? shoulder : foot,false,false);
            // The join and first control are displaced laterally from the original chord.
            double offset = Math.Abs(JoinBow * bow);
            double handle = offset * (1 + (1 - StraightFraction) / (3 * StraightFraction));
            if (bow == 0 || preview.Accept(handle,1))
                dc.LineTo(reverse ? foot : shoulder,true,false);
            else if (preview.Accept(offset * (4.0/9) / (3 * StraightFraction),0))
            {
                // Keep the loaded join. Only straighten the short shoulder curve.
                dc.LineTo(LegControls(foot,shoulder,bow,out _,out _),true,false);
                dc.LineTo(reverse ? foot : shoulder,true,false);
            }
            else DrawLoopLeg(dc,foot,shoulder,bow,reverse);
        }

        private static void DrawLoopLeg(YarnPathWriter ctx, Point foot, Point shoulder,
            double bow, bool reverse)
        {
            if (bow == 0)
            {
                ctx.LineTo(reverse ? foot : shoulder, true, false);
                return;
            }
            Point join = LegControls(foot, shoulder, bow,
                out Point control1, out Point control2);
            if (reverse)
            {
                ctx.BezierTo(control2, control1, join, true, false);
                ctx.LineTo(foot, true, false);
            }
            else
            {
                ctx.LineTo(join, true, false);
                ctx.BezierTo(control1, control2, shoulder, true, false);
            }
        }

        private StreamGeometry CreateOneJacCombRight(double w1, double w2, double h1, List<(int start, int end)> xlist,int location_i,Point limitLeftTop, Point limitRightFoot, int rowDiv, FabricBedField field = null, bool periodic = false, YarnLayers layers = null)
        {//直接将少梳的画法拿过来使用Y需要除以 designRowCourse（由调用方在 UI 线程取好传入，本方法跑在 Parallel 后台线程）
            StreamGeometry geometry = new StreamGeometry();
            if (xlist == null || xlist.Count == 0)
            {
                geometry.Freeze();  //提前返回的空几何也冻结，保证跨线程使用安全
                return geometry;
            }
            geometry.FillRule = FillRule.EvenOdd;           //填充方式
            var verts = ComputeColumnVertices(w1, w2, h1, xlist, location_i, limitLeftTop, rowDiv);   //与预计算共用同一顶点算法
            double Offset(int row, int start, int end)
            {
                if (field == null) return 0;
                int course = periodic ? row % xlist.Count : row;
                return field.Shift(FabricBedField.Contact(location_i, start, end), course);
            }
            // Move entry and exit equally towards the eye axis, in yarn
            // travel order. The underlap and the leg must use the same point.
            double EntryShift(int row, int start, int end) => start == end || field == null ? 0 :
                Math.Sign(start - end) * field.FootInset(FabricBedField.Contact(location_i, start, end), row);
            var floats = field?.Floats(location_i, xlist);
            double startDx = Offset(0, xlist[0].start, xlist[0].end)
                + EntryShift(0, xlist[0].start, xlist[0].end);
            double startY = limitRightFoot.Y - (field?.Vertical(
                FabricBedField.Contact(location_i, xlist[0].start, xlist[0].end), 0) ?? 0) / rowDiv;
            var legPreview = layers == null || floats?.GuideOnly == true ? null : new PreviewLines();
            // Mixed floats and guide-only yarns retain all original underlap commands.
            var bridgePreview = legPreview != null && xlist.All(pair => pair.start != pair.end)
                ? new PreviewLines() : null;
            var sectionOwner = xlist.Count > 32 || layers?.Screen != null ? layers : null;
            var bridgeSource = bridgePreview?.Path;
            using (var distantLegs = legPreview == null ? null : new YarnPathWriter(legPreview.Path,sectionOwner,64))
            using (var distantBridge = bridgePreview == null ? null : new YarnPathWriter(bridgePreview.Path,sectionOwner))
            using (var legs = layers == null ? null : new YarnPathWriter(layers.Legs,sectionOwner,64))
            using (var crown = layers == null ? null : new YarnPathWriter(layers.Crown,sectionOwner))
            using (var interlocked = layers == null ? null : new YarnPathWriter(layers.InterlockedCrown,sectionOwner))
            using (var marks = layers?.VMarks?.Open())
            using (var held = layers == null ? null : new YarnPathWriter(layers.HeldFloat,sectionOwner))
            using (var ctx = new YarnPathWriter(geometry,sectionOwner))
            {
                Point previousShoulder = default;
                Point previousAnchor = new Point(location_i - xlist[0].start + w1 + startDx, startY);
                if (floats?.Stationary == true)
                    field.TraceStationaryGuide(ctx, held, floats, location_i + floats.GuideShift(0) + 1 - xlist[0].start,
                        xlist.Count, rowDiv, verts[0].y, periodic);
                else if (floats?.GuideOnly == true)
                    floats.TraceGuides(ctx, xlist, 0, rowDiv, location_i, new Point(0, verts[0].y), default, periodic, held: held);
                else if (xlist[0].start <= xlist[0].end)     //设置起点，连到终点位置（首尾循环）
                {
                    ctx.BeginFigure(new Point(location_i - xlist[0].start + w1 + startDx,startY), false, false);
                }
                else
                    ctx.BeginFigure(new Point(location_i - xlist[0].start + 1 - w1 + startDx, startY), false, false);
                if (distantBridge != null)
                    distantBridge.BeginFigure(new Point(location_i - xlist[0].start +
                        (xlist[0].start <= xlist[0].end ? w1 : 1 - w1) + startDx,startY),false,false);
                int drawCount = floats?.GuideOnly == true ? 0 : xlist.Count + (periodic ? 1 : 0);
                for (int index = 0; index < drawCount; index++)
                {
                    int row = index % xlist.Count;
                    int span = floats?.Steps[row] ?? 0;
                    if (span < 0) { bridgePreview = null; continue; }
                    var v = verts[index];
                    double y = v.y, xBeginLFlip = v.xbf;
                    int x1 = v.x1, x2 = v.x2, nextXRight = v.nextXRight;
                    if (x1 != x2)
                        y -= (field?.Vertical(FabricBedField.Contact(location_i, x1, x2), row) ?? 0) / rowDiv;
                    double anchorX = v.anchorX + EntryShift(row, x1, x2);   // P1＝交叉/钩点
                    double headDx = Offset(index, x1, x2);

                    //基础连法
                    if (x1 == x2)   //衬纬
                    {
                        // Retain the original guide positions and layer for opposite-bed ties.
                        var top = floats != null
                            ? new Point(floats.MixedX(location_i,row,x1), y - (floats.OnEye(row) ? floats.EyeHeight[row] / rowDiv : 0))
                            : new Point(xBeginLFlip + headDx, y);
                        // A tie constrains a point, not a fixed .4-unit upright.
                        // Leave the open tail intact when there is no next anchor.
                        if (floats != null && index + 1 < drawCount)
                        {
                            ctx.LineTo(top, true, false);
                            previousAnchor = top;
                            continue;
                        }
                        var bottom = new Point(top.X, top.Y - .4);
                        var next = bottom;
                        if (index + 1 < drawCount)
                        {
                            var dest = verts[index + 1];
                            int target = (index + 1) % xlist.Count;
                            bool guide = dest.x1 == dest.x2;
                            double dx = Offset(target, dest.x1, dest.x2);
                            double dy = guide ? 0 : (field?.Vertical(FabricBedField.Contact(location_i, dest.x1, dest.x2), target) ?? 0) / rowDiv;
                            if (guide && floats != null)
                                next = new Point(floats.MixedX(location_i,target,dest.x1), dest.y - (floats.OnEye(target) ? floats.EyeHeight[target] / rowDiv : 0));
                            else next = new Point(dx + (guide ? dest.xbf : dest.anchorX + EntryShift(target, dest.x1, dest.x2)), dest.y - dy);
                        }
                        double pitch = field?.CoursePitch ?? 1;
                        FloatPlan.HeldCorner(ctx, previousAnchor, top, bottom, rowDiv, pitch);
                        FloatPlan.HeldCorner(ctx, top, bottom, next, rowDiv, pitch);
                        previousAnchor = bottom;
                    }
                    else
                    {
                        bool afterFloat = floats != null && (periodic || row > 0)
                            && floats.Steps[(row + xlist.Count - 1) % xlist.Count] < 0;
                        bool bridgeFeet = layers != null && index > 0 && !afterFloat
                            && verts[index - 1].x1 != verts[index - 1].x2;
                        if (afterFloat)
                        {
                            bridgePreview = null;
                            ctx.BeginFigure(new Point(anchorX + headDx, y), false, false);
                        }
                        else if (!v.skipP1 && !bridgeFeet)
                        {
                            distantBridge?.LineTo(new Point(anchorX + headDx, y),true,false);
                            ctx.LineTo(new Point(anchorX + headDx, y), true, false);//与上方连接线到弧起点（P1＝交叉顶点，按行位移）
                        }
                        // One eye per knitted needle, including the intermediate needles of a multiple overlap.
                        int firstNeedle = FabricBedField.Contact(location_i, x1, x2);
                        int footRow = periodic ? index % xlist.Count : index;
                        int arcRow = periodic ? (index + 1) % xlist.Count : index + 1;
                        int eyeCount = Math.Abs(x1 - x2);
                        for (int eye = 0; eye < eyeCount; eye++)
                        {
                            int needle = firstNeedle + 2 * eye * nextXRight;
                            var shape = field?.LoopShape(needle, footRow, arcRow)
                                ?? (width: 1d, crown: 1d, leftBow: 0d, rightBow: 0d, rounding: 0d, seat: 0d);
                            double footShift = field?.Shift(needle, footRow) ?? 0;
                            double arcShift = field?.Shift(needle, arcRow) ?? 0;
                            double origin = xBeginLFlip + eye * nextXRight;
                            double center = origin + nextXRight * (eye == 0 ? w2 : h1);
                            double insetX = nextXRight * (field?.FootInset(needle, footRow) ?? 0);
                            double footStart = eye == 0 ? anchorX : origin + nextXRight * (2 * w2 - 3 * w1) + insetX;
                            double footY = eye == 0 ? y : v.y - (field?.Vertical(needle, footRow) ?? 0) / rowDiv;
                            var entry = new Point(footStart + footShift, footY);
                            var exit = new Point(origin + nextXRight * (2 * w2 - w1) - insetX + footShift, footY);
                            if (eye > 0)
                            {
                                ctx.LineTo(entry, true, false);
                                distantBridge?.LineTo(entry,true,false);
                            }
                            double keep = LoopLegTiltKeep * shape.width;
                            int prev = periodic ? (footRow + xlist.Count - 1) % xlist.Count : footRow - 1;
                            var nest = field?.Nesting(needle, footRow, prev, layers?.MachineIndex ?? 0)
                                ?? (inner: 0d, depth: 0d);
                            // Project the outer crown upwards; depth itself is not extra loop width.
                            double lift = field?.CrownLift(nest.inner) ?? 0;
                            double drop = field?.ShoulderDrop(needle, footRow, shape.crown) ?? 0;
                            double arcY = v.y - (1 + lift - drop + (field?.Vertical(needle, arcRow) ?? 0)) / rowDiv;
                            var from = new Point(center + (origin - center) * keep + arcShift, arcY);
                            var to = new Point(center + (origin + nextXRight * 2 * h1 - center) * keep + arcShift, arcY);
                            double width = Math.Abs(to.X - from.X);
                            // Larger interlocking stacks make the enclosing legs bow farther out.
                            double wrap = LegWrap(width, nest.inner * (.5 + Math.Min(.4, nest.depth)), shape.rounding);
                            double left = -width * shape.leftBow - wrap, right = width * shape.rightBow + wrap;
                            // Compress only the contacting shoulder. Preserve the loop feet and
                            // the underlap anchors, even when the eye runs right to left.
                            var inset = field?.LegInsets(needle, footRow) ?? default;
                            if (inset.left > 0 || inset.right > 0)
                            {
                                double dl = Math.Min(width * .30, inset.left);
                                double dr = Math.Min(width * .30, inset.right);
                                bool forward = from.X < to.X;
                                from.X += forward ? dl : -dr;
                                to.X += forward ? -dr : dl;
                                keep *= (width - dl - dr) / width;
                            }
                            // Use the solved leg endpoints after nesting and shoulder inset.
                            // The extra closing course and neighbouring repeat copies are not new eyes.
                            if (marks != null && index < xlist.Count)
                            {
                                var tip = new Point((entry.X + exit.X) * .5, footY);
                                int repeatWidth = field?.RepeatWidth ?? 0;
                                double dx = repeatWidth > 0 ? -repeatWidth *
                                    Math.Floor((tip.X + YarnView.RepeatOrigin) / repeatWidth) : 0;
                                var offset = new Vector(dx,0);
                                marks.BeginFigure(from + offset,false,false);
                                marks.LineTo(tip + offset,true,false);
                                marks.LineTo(to + offset,true,false);
                            }
                            // Keep the original unloaded arc. Under load specify the rise directly:
                            // rise = ry * (1 - cos(angle)), half chord = rx * sin(angle).
                            var radii = CrownRadii(to.X - from.X, 2 * w2 * keep, 4 * h1,
                                shape.rounding, shape.crown);
                            if (bridgeFeet && eye == 0)
                                DrawFootBridge(ctx, previousShoulder, previousAnchor, entry, from,
                                    field?.CoursePitch ?? 1, rowDiv, bridgePreview == null ? null : distantBridge, bridgePreview);
                            if (distantLegs != null)
                            {
                                PreviewLeg(distantLegs,legPreview,entry,from,from.X < to.X ? left : right,false);
                                PreviewLeg(distantLegs,legPreview,exit,to,from.X < to.X ? right : left,true);
                            }
                            legs?.BeginFigure(entry, false, false);
                            DrawLoopLeg(legs ?? ctx, entry, from, from.X < to.X ? left : right, false);
                            var head = interlocked != null && field?.HasEye(needle, arcRow) == true
                                ? interlocked : crown;
                            head?.BeginFigure(from, false, false);
                            (head ?? ctx).ArcTo(to, radii, 180, false,
                                x1 > x2 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
                            legs?.BeginFigure(to, false, false);
                            DrawLoopLeg(legs ?? ctx, exit, to, from.X < to.X ? right : left, true);
                            if (span > 1 && index < xlist.Count && eye == eyeCount - 1)
                            {
                                int target = (row + span) % xlist.Count;
                                var dest = verts[target];
                                var entryPoint = new Point(dest.anchorX + EntryShift(target, dest.x1, dest.x2)
                                    + Offset(target, dest.x1, dest.x2), dest.y -
                                      (field?.Vertical(FabricBedField.Contact(location_i,dest.x1,dest.x2),target) ?? 0) / rowDiv);
                                bridgePreview = null;
                                floats.Trace(ctx, xlist, row, rowDiv, exit, entryPoint, location_i, v.y, held);
                            }
                            else if (layers != null)
                            {
                                ctx.BeginFigure(exit, false, false);
                                distantBridge?.BeginFigure(exit,false,false);
                            }
                            previousShoulder = to;
                            previousAnchor = exit;
                        }
                    }
                }
            }
            if (layers != null)
            {
                if (legPreview?.Changed > 0)
                {
                    legPreview.Path.Freeze();
                    layers.LegPreview = legPreview;
                }
                if (bridgePreview?.Changed > 0)
                {
                    bridgePreview.Path.Freeze();
                    layers.BridgePreview = bridgePreview;
                }
                if (layers.LegPreview == null) layers.ForgetSections(legPreview?.Path);
                if (layers.BridgePreview == null) layers.ForgetSections(bridgeSource);
                layers.VMarks?.Freeze();
                layers.Legs.Freeze();
                layers.Crown.Freeze();
                layers.InterlockedCrown.Freeze();
                layers.HeldFloat.Freeze();
                layers.Underlap = geometry;
            }
            geometry.Freeze();
            return geometry;
        }
		
        private StreamGeometry CreateOneJacCombLeft(double w1, double w2, double h1, double h2, List<(int start, int end)> xlist, int location_i, Point limitLeftTop, Point limitRightFoot)//直接将少梳的画法拿过来使用Y需要除以2
        {
            double xradius = w2, yradius = h2;
            double xEndL = 0; //承接上方的弧终点
            StreamGeometry geometry = new StreamGeometry();
            if (xlist == null)
            {
                return geometry;
            }
            geometry.FillRule = FillRule.EvenOdd;           //填充方式
            //pathStart = $" M {connectL * needleDistance + originX - startX * needleDistance + initOffX},{originY} ";
            using (StreamGeometryContext ctx = geometry.Open())
            {
                if (xlist[0].start <= xlist[0].end)     //设置起点，连到终点位置（首尾循环）
                {
                    ctx.BeginFigure(new Point(location_i - xlist[0].start  + w1, limitRightFoot.Y), false, false);
                }
                else
                    ctx.BeginFigure(new Point(location_i - xlist[0].start + 1 - w1, limitRightFoot.Y), false, false);
                int nextXRight = 1;
                int x1, x2;
                double y;
                for (int index = 0; index <= xlist.Count; index++)  //所有行
                {
                    if (index < xlist.Count)    //正常
                    {
                        x1 = xlist[index].start;
                        x2 = xlist[index].end;
                    }
                    else    //终点的情况，当作初始位置（首尾循环）
                    {
                        x1 = xlist[0].start;
                        x2 = xlist[0].end;
                    }
                    y = (xlist.Count + limitLeftTop.Y * 2 - index) / 2;//从下方画起(垂直翻转坐标）//直接将少梳的画法拿过来使用Y需要除以2

                    //确定弧线起终点
                    if (x1 < x2)    //起点<终点，设在终点左右
                    {
                        xEndL = 1 - x1 + xradius;
                        nextXRight = 1;
                    }
                    else if (x1 > x2)   //起点>终点，设在起点左右
                    {
                        xEndL = 2 - x1 - xradius;
                        nextXRight = -1;
                    }
                    else    //起点=终点
                    {
                        int current = index > 0 ? index : xlist.Count;

                        if (x1 < xlist[current - 1].end)//当前<前末端
                        {
                            xEndL = 1 - x1 + xradius;
                        }
                        else if (x1 > xlist[current - 1].end)//当前>前末端
                        {
                            xEndL = 2 - x1 - xradius;
                        }
                        else//和前末端一致，顺延之前终点
                        {
                            if (xlist[current - 1].start > xlist[current - 1].end)
                            {
                                xEndL = 1 - x1 + xradius;
                            }
                            else
                            {
                                xEndL = 2 - x1 - xradius;
                            }
                        }
                        //x = x1;
                    }
                    double xBeginLFlip = location_i - xEndL ;
                    //double xFilp = totalBmpWidth - x + baseOffset;

                    //基础连法
                    if (x1 == x2)   //衬纬
                    {
                        ctx.LineTo(new Point(xBeginLFlip, y), true, false);
                        ctx.LineTo(new Point(xBeginLFlip, y - 0.4), true, false);
                    }
                    else
                    {
                        int vIndex = index;
                        if (index == xlist.Count - 1)
                        {
                            vIndex = -1;
                        }
                        if (index <= xlist.Count)
                        {
                            if (vIndex != 0)
                            {
                                ctx.LineTo(new Point(xBeginLFlip + nextXRight * w1, y), true, false);//与上方连接线到弧起点
                            }
                            if (Math.Abs(x1 - x2) <= 2)
                            {
                                ctx.LineTo(new Point(xBeginLFlip, y - 0.5), true, false);//与上方连接线到弧起点
                                ctx.ArcTo(new Point(xBeginLFlip + nextXRight * 2 * h2, y - 0.5), new System.Windows.Size(2 * xradius, 4 * yradius), 180, false, (x1 > x2) ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);//下圆弧
                                ctx.LineTo(new Point(xBeginLFlip + nextXRight * 2 * w2 - nextXRight * w1, y), true, false);//与上方连接线到弧起点                                                                                                                                                                   //ctx.BezierTo(new Point(xBeginLFlip + 0.5 * nextXRight * xradius, y - 0.2 / 2), new Point(xBeginLFlip + 2 * nextXRight * xradius, y - 0.5-h2), new Point(xBeginLFlip + 2 * nextXRight * xradius, y + 0.1 / 2), true, true);
                            }
                            if (Math.Abs(x1 - x2) == 2)
                            {//重经
                                ctx.LineTo(new Point(xBeginLFlip + nextXRight * 2 * w2 - 3 * nextXRight * w1 + nextXRight, y), true, false);//与上方连接线到弧起点
                                ctx.LineTo(new Point(xBeginLFlip + nextXRight, y - 0.5), true, false);//与上方连接线到弧起点
                                ctx.ArcTo(new Point(xBeginLFlip + nextXRight * 2 * h2 + nextXRight, y - 0.5), new System.Windows.Size(2 * xradius, 4 * yradius), 180, false, (x1 > x2) ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);//下圆弧
                                ctx.LineTo(new Point(xBeginLFlip + nextXRight * 2 * w2 - nextXRight * w1 + nextXRight, y), true, false);//与上方连接线到弧起点     
                            }
                        }
                    }
                }
            }
            geometry.Freeze();
            return geometry;
        }
        private Brush GetfullyopaqueColor(Brush strokeColor) 
        {
            if (strokeColor is SolidColorBrush solidBrush)
            {
                // 取出原来的颜色
                Color oldColor = solidBrush.Color;

                // 创建新颜色：只替换 A 通道，RGB 保持不变
                // byte newAlpha = 0~255  0=完全透明，255=不透明
                Color newColor = Color.FromArgb(255, oldColor.R, oldColor.G, oldColor.B);

                // 替换成新 Brush
                strokeColor = new SolidColorBrush(newColor);
            }
            return strokeColor;
        }

        private static void AddPath(Canvas mainCanvas, string data, double left, double top, string strokeColor, double strokeThickness = 1)
        {
            Path path = new Path
            {
                Stroke = (SolidColorBrush)new BrushConverter().ConvertFrom(strokeColor),
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent,
                Data = Geometry.Parse(data)
            };
            path.StrokeThickness = strokeThickness;
            Canvas.SetLeft(path, left);
            Canvas.SetTop(path, top);

            mainCanvas.Children.Add(path);
        }

        //将原料转为对应颜色
        public Color MaterialToColor(string MaterialName, MainWindow mainWindow) 
        {
            return MaterialColor(mainWindow._db.Queryable<MaterialCharacteristics>().First(a => a.MaterialName == MaterialName));
        }

        private static Color MaterialColor(MaterialCharacteristics materias)
        {
            // 原料名可能为空或不在特性表中，First 返回 null；直接取 .MaterialColor 会抛 NRE 使整幅 2D 仿真崩溃。
            // 兜底为中性灰（与成功路径同 alpha=150），保证未配置原料时仍能出图而非崩溃。
            if (string.IsNullOrEmpty(materias?.MaterialColor))
                return Color.FromArgb(150, 128, 128, 128);
            string hex = materias.MaterialColor.Trim().TrimStart('#').ToUpperInvariant();
            if (hex.Length < 6)
                return Color.FromArgb(150, 128, 128, 128);
            // 1. 预处理：移除 # 号，转大写（避免大小写问题）
            // R：前2位
            int r = int.Parse(hex.Substring(0, 2), NumberStyles.HexNumber);
            // G：中间2位（80 → 128）
            int g = int.Parse(hex.Substring(2, 2), NumberStyles.HexNumber);
            // B：后2位（80 → 128）
            int b = int.Parse(hex.Substring(4, 2), NumberStyles.HexNumber);
            return Color.FromArgb(150,(byte)r, (byte)g, (byte)b);
        }
        #endregion
        /// <summary>
        /// 绘制基本组织为线圈结构
        /// </summary>
        /// <param name="smText"></param>
        /// <param name="w1"></param>
        /// <param name="w2"></param>
        /// <param name="h1"></param>
        /// <param name="h2"></param>
        /// <param name="originX"></param>
        /// <param name="originY"></param>
        /// <param name="needleDistance"></param>
        /// <param name="color"></param>
        /// <param name="width"></param>
        /// <param name="height"></param>
        /// <param name="needleBedNum"></param>
        /// <param name="fromRight"></param>右起
        /// <returns></returns>
        public static BitmapSource Simulation2DDrawToImg(
            string smText,
            double w1, double w2,
           double h1, double h2,
           double originX, double originY,
           double needleDistance,
           Color color,
           int width,
           int height,
           int needleBedNum,
           bool fromRight
           )
        {
            // 定义一个唯一的标记，确保它不会出现在原始字符串中
            string uniqueMarker = "___";
            // 使用正则表达式替换连续的 '/' 为唯一标记
            string preprocessedStr = Regex.Replace(smText, @"/+", uniqueMarker);
            // 使用唯一标记分割字符串，并过滤掉空字符串
            string[] parts = preprocessedStr.Split(new string[] { uniqueMarker }, StringSplitOptions.RemoveEmptyEntries);
            // 处理字符串部分
            string fullpath = getPath(w1, w2, h1, h2, originX, originY, needleDistance, parts, 0, false);//基本组织已在画布结束后进行左起进行翻转，故此处固定fasle
            StreamGeometry geometry = Geometry.Parse(fullpath) as StreamGeometry;
            RenderTargetBitmap renderBitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            // 创建 DrawingVisual
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext drawingContext = drawingVisual.RenderOpen())
            {
                RenderOptions.SetEdgeMode(drawingVisual, EdgeMode.Aliased);
                drawingContext.DrawGeometry(null, new Pen(new SolidColorBrush(color), 1), geometry);
            }
            // 渲染 DrawingVisual 到 RenderTargetBitmap
            renderBitmap.Render(drawingVisual);
            // 将 RenderTargetBitmap 转换为 BitmapSource
            BitmapSource bitmapSource = renderBitmap;
            if (fromRight)
            {
                bitmapSource = GetHorizontalMirror(bitmapSource);
            }
            BitmapSource blankGrid = CreateGridGeometry(width, height, needleBedNum);
            BitmapSource combined = OverlayBitmaps(CreateX(width, height, needleBedNum, fromRight), bitmapSource, 0.8);    //合并网格图与走线图
            return combined;
        }

        public static BitmapSource GetHorizontalMirror(BitmapSource source)
        {
            if (source == null)
                return null;

            // 创建水平镜像变换（X轴缩放为-1，Y轴不变）
            var transform = new ScaleTransform
            {
                ScaleX = -1,   // 水平翻转
                ScaleY = 1,    // 垂直方向不变
                CenterX = source.Width / 2,  // 以图像中心为变换原点（避免偏移）
                CenterY = source.Height / 2
            };

            // 应用变换得到镜像后的BitmapSource
            return new TransformedBitmap(source, transform);
        }

        private static BitmapSource CreateGridGeometry(int width, int height, int needleBedNum)
        {
            // 定义网格的参数 
            int rows = 6;
            int columns = 5;
            double gridWidth = width;
            double gridHeight = height;

            // 创建 StreamGeometry 对象 
            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                // 绘制水平网格线 
                for (int i = 1; i < rows; i++)
                {
                    if (needleBedNum == Global_BTYPE.BTYPE_SNB && i <= 2) {
                        continue;
                    }
                    double y = i * (gridHeight / rows);
                    context.BeginFigure(new Point(15, y), false, false);
                    context.LineTo(new Point(gridWidth - 5, y), true, false);
                }
                // 绘制垂直网格线 
                for (int i = 1; i < columns; i++)
                {
                    double x = i * (gridWidth / columns);
                    context.BeginFigure(new Point(x, 0), false, false);
                    if (needleBedNum == Global_BTYPE.BTYPE_SNB)
                    {
                        context.BeginFigure(new Point(x, (gridHeight / rows) * 2), false, false);
                    }
                    context.LineTo(new Point(x, gridHeight - gridHeight / rows), true, false);
                }
            }
            RenderTargetBitmap renderBitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            // 创建虚线 Pen（颜色、粗细、虚线模式）
            Pen dashedPen = new Pen(
                Brushes.Black,  // 网格线颜色（根据需求调整）
                0.8               // 线条粗细（根据需求调整）
            );
            dashedPen.DashStyle = DashStyles.Dash; // 标准虚线模式（可自定义）
            // 创建 DrawingVisual
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext drawingContext = drawingVisual.RenderOpen())
            {
                drawingContext.DrawGeometry(
                    null,
                    dashedPen,
                    geometry);
            }
            // 渲染 DrawingVisual 到 RenderTargetBitmap
            renderBitmap.Render(drawingVisual);
            // 将 RenderTargetBitmap 转换为 BitmapSource
            BitmapSource bitmapSource = renderBitmap;
            return bitmapSource;
            // 将 StreamGeometry 应用到 Path 元素 
            //GridPath.Data = geometry;
        }

        public static BitmapSource CreateX(int width, int height, int needleBedNum, bool fromRight)
        {
            var formattedText = new FormattedText("    4       3       2       1    0", CultureInfo.GetCultureInfo("en-us"),
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    double.Parse("8"),
                    System.Windows.Media.Brushes.Black,
                    1.25
                    );
            if (fromRight)
            {
                formattedText = new FormattedText("    0       1       2       3    4", CultureInfo.GetCultureInfo("en-us"),
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    double.Parse("8"),
                    System.Windows.Media.Brushes.Black,
                    1.25
                    );
            }
            var F1 = new FormattedText("F", CultureInfo.GetCultureInfo("en-us"),
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    double.Parse("11"),
                    System.Windows.Media.Brushes.Black,
                    1.25
                    );
            var B1 = new FormattedText("B", CultureInfo.GetCultureInfo("en-us"),
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    double.Parse("11"),
                    System.Windows.Media.Brushes.Black,
                    1.25
                    );
            var F2 = new FormattedText("F", CultureInfo.GetCultureInfo("en-us"),
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    double.Parse("11"),
                    System.Windows.Media.Brushes.Black,
                    1.25
                    );
            var B2 = new FormattedText("B", CultureInfo.GetCultureInfo("en-us"),
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    double.Parse("11"),
                    System.Windows.Media.Brushes.Black,
                    1.25
                    );
            WriteableBitmap tempBitmap = new WriteableBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
            //int A = MainWindow.machine.NeedleBedNum;
            tempBitmap.FillText(formattedText, 0, 75, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
            if (needleBedNum == Global_BTYPE.BTYPE_DNB && !fromRight)
            {
                tempBitmap.FillText(F1, 8, 49, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
                tempBitmap.FillText(B1, 8, 35, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
                tempBitmap.FillText(F2, 8, 21, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
                tempBitmap.FillText(B2, 8, 7, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
            }
            if (needleBedNum == Global_BTYPE.BTYPE_DNB && fromRight)
            {
                tempBitmap.FillText(F1, 93, 49, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
                tempBitmap.FillText(B1, 93, 35, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
                tempBitmap.FillText(F2, 93, 21, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
                tempBitmap.FillText(B2, 93, 7, (Color)ColorConverter.ConvertFromString("#FFBE0000"));
            }
            BitmapSource blankGrid = CreateGridGeometry(width, height, needleBedNum);
            BitmapSource blankGridAndX = OverlayBitmaps(blankGrid, tempBitmap, 0.8);//合并网格图与下标
            //DrawMethods.SaveWritebitmap(new WriteableBitmap(blankGridAndX), "D:\\TestPic\\blankGridAndX.png");
            return blankGridAndX;
        }

        public static BitmapSource OverlayBitmaps(BitmapSource background, BitmapSource foreground,
                                           double opacity = 1.0, AlignmentX alignmentX = AlignmentX.Center,
                                           AlignmentY alignmentY = AlignmentY.Center)
        {
            // 创建 DrawingVisual 用于绘制
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext dc = drawingVisual.RenderOpen())
            {
                // 1. 绘制背景图像
                dc.DrawImage(background, new Rect(0, 0, background.PixelWidth, background.PixelHeight));

                // 2. 计算前景图像的位置（根据对齐方式）
                double x = 0, y = 0;
                switch (alignmentX)
                {
                    case AlignmentX.Left: x = 0; break;
                    case AlignmentX.Center: x = (background.PixelWidth - foreground.PixelWidth) / 2; break;
                    case AlignmentX.Right: x = background.PixelWidth - foreground.PixelWidth; break;
                }
                switch (alignmentY)
                {
                    case AlignmentY.Top: y = 0; break;
                    case AlignmentY.Center: y = (background.PixelHeight - foreground.PixelHeight) / 2; break;
                    case AlignmentY.Bottom: y = background.PixelHeight - foreground.PixelHeight; break;
                }

                // 3. 绘制前景图像（可设置透明度）
                dc.PushOpacity(opacity);
                dc.DrawImage(foreground, new Rect(x, y, foreground.PixelWidth, foreground.PixelHeight));
                dc.Pop();
            }

            // 4. 渲染为新的 BitmapSource
            RenderTargetBitmap result = new RenderTargetBitmap(
                background.PixelWidth, background.PixelHeight,
                96, 96, PixelFormats.Pbgra32);
            result.Render(drawingVisual);
            return result;
        }

        //双针床
        public static BitmapSource Simulation2DDrawToImgDoubleNeedle(
            string smTextF,//前针
            string smTextB,//后针
            double w1, double w2,
            double h1, double h2,
            double originX, double originY,
            double needleDistance,
            Color color,
            int width,
            int height
           )
        {
            string path = GetPathFromString(smTextF, w1, w2, h1, h2, originX, originY, needleDistance);
            path += GetPathFromString(smTextB, w1, w2, h1, h2, originX, originY, needleDistance, 2.5 * needleDistance);
            StreamGeometry geometry = Geometry.Parse(path) as StreamGeometry;
            RenderTargetBitmap renderBitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            // 创建 DrawingVisual
            DrawingVisual drawingVisual = new DrawingVisual();
            using (DrawingContext drawingContext = drawingVisual.RenderOpen())
            {
                drawingContext.DrawGeometry(null, new Pen(new SolidColorBrush(color), 1), geometry);
            }
            // 渲染 DrawingVisual 到 RenderTargetBitmap
            renderBitmap.Render(drawingVisual);
            // 将 RenderTargetBitmap 转换为 BitmapSource
            BitmapSource bitmapSource = renderBitmap;
            return bitmapSource;
            // System.Diagnostics.Debug.WriteLine("图形Path:" + fullpath);
        }

        private static string GetPathFromString(
           string smTextF,
           double w1, double w2,
           double h1, double h2,
           double originX, double originY,
           double needleDistance,
           double rowOffset = 0
            )
        {
            string pathStart = "", path = "";
            // 定义一个唯一的标记，确保它不会出现在原始字符串中
            string uniqueMarker = "___";
            // 使用正则表达式替换连续的 '/' 为唯一标记
            string preprocessedStr = Regex.Replace(smTextF, @"/+", uniqueMarker);

            // 使用唯一标记分割字符串，并过滤掉空字符串
            string[] parts = preprocessedStr.Split(new string[] { uniqueMarker }, StringSplitOptions.RemoveEmptyEntries);
            int offset = 0;//偏移针距数
            int curNiddlePositionStart = 0;//当前针开始所在位置，第一个记为0
            int curNiddlePositionEnd = 0;//当前针结束所在位置，第一个记为0
            int nextNiddlePositionStart = 0;//下一个针开始所在位置
            bool midLine = false;//判断是否走直线
            //bool preMidLine = false;//上一个是否走直线
            // 处理字符串部分
            bool isRight = true, nextRight = false;

            double initOffX = 0;
            if (int.Parse(parts[0].Split('-')[0]) > int.Parse(parts[0].Split('-')[1]))
            {
                initOffX = -w1 + rowOffset;
            }
            else if (int.Parse(parts[0].Split('-')[0]) < int.Parse(parts[0].Split('-')[1]))
            {
                initOffX = w1 + rowOffset;
            }

            pathStart = $" M {originX + initOffX},{originY} ";

            for (int i = 0; i < parts.Length; i++)
            {
                int A0 = int.Parse(parts[i].Split('-')[0]);     //A0-A1/B0-B1中的A0
                int A1 = int.Parse(parts[i].Split('-')[1]);     //A1/B0中的A1
                int B0, B1;                                     //A/B0-B中的B0,B

                curNiddlePositionStart = ClsSimulation2D.judgeNiddlePositionStart(A0, A1);
                curNiddlePositionEnd = ClsSimulation2D.judgeNiddlePositionEnd(A0, A1);
                if (i == parts.Length - 1)//最后一个
                {
                    B0 = int.Parse(parts[0].Split('-')[0]);
                    B1 = int.Parse(parts[0].Split('-')[1]);
                }
                else
                {
                    B0 = int.Parse(parts[i + 1].Split('-')[0]);
                    B1 = int.Parse(parts[i + 1].Split('-')[1]);
                }
                if (A0 < A1)
                {
                    isRight = false;
                }
                else
                {
                    isRight = true;
                }
                if (B0 > B1)
                {
                    nextRight = false;
                }
                else
                {
                    nextRight = true;
                }
                nextNiddlePositionStart = ClsSimulation2D.judgeNiddlePositionStart(B0, B1);
                //校验parts[i]
                // 正则表达式匹配整数-整数的格式
                string pattern = @"^-?\d+\s*-\s*-?\d+$";
                if (!Regex.IsMatch(parts[i], pattern))
                {
                    MessageBox.Show($"第{i + 1}个数码:'{parts[i]}'格式错误");
                    return null;
                }

                offset = curNiddlePositionEnd - nextNiddlePositionStart;
                if (Math.Abs(A0 - A1) > 1)//前重经
                {
                    if (A1 != B0)
                    {
                        //offset += A1 - A0 - Math.Sign(A1 - A0);
                    }
                    else
                    {
                        offset = 0;
                    }
                }
                //成圈
                double offSetX = 0;
                //中线偏移
                if (A0 == A1)
                {
                    if (!midLine)
                    {
                        if (isRight)
                        {
                            offSetX = -w1;
                        }
                        else
                        {
                            offSetX = w1;
                        }
                    }
                }
                //形变
                double deta = w1;
                bool xb = false;//是否产生形变
                switch (A0 - A1)
                {
                    case 0:
                        path += $" a {w1 / 2},{h2} 180 0 1 0,{-h2 / 4} ";
                        midLine = true;
                        break;
                    case -1:
                        if (xb)
                        {
                            path += ClsSimulation2D.Path0_1B(w1, w2, h1, h2, deta);
                        }
                        else
                        {
                            path += ClsSimulation2D.Path0_1(w1, w2, h1, h2);
                        }

                        midLine = false;
                        break;
                    case 1:
                        if (xb)
                        {
                            path += ClsSimulation2D.Path1_0B(w1, w2, h1, h2, deta);
                        }
                        else
                        {
                            path += ClsSimulation2D.Path1_0(w1, w2, h1, h2);
                        }

                        midLine = false;
                        break;
                    case <= -2:
                        path += ClsSimulation2D.Path0_2(w1, w2, needleDistance, h1, h2, Math.Abs(A0 - A1 + 1));
                        midLine = false;
                        break;
                    case >= 2:
                        path += ClsSimulation2D.Path2_0(w1, w2, needleDistance, h1, h2, A0 - A1 - 1);
                        midLine = false;
                        break;
                }
                //生成延展线
                bool nextMiddleLine = false;//下一个是否是缺垫（走直线）
                if (B0 == B1)
                {
                    nextMiddleLine = true;
                }
                if (!midLine)
                {
                    path += ClsSimulation2D.ExtendLine(w1, w2, needleDistance, h1, h2, A1, parts, offset, isRight, nextRight, nextMiddleLine);
                }
                else
                {
                    path += $" l {offset * needleDistance},{-h1} ";//- Math.Sign(offset) * w1
                    if (!nextMiddleLine)
                    {
                        if (nextRight)
                        {
                            path += $" a {w1},{h2 / 4} 180 0 0 {w1},0 ";
                        }
                        else
                        {
                            path += $" l {-w1},{0} ";
                        }
                    }
                }
            }
            string fullpath = path + path;
            return pathStart + fullpath;
        }

        private static string getPath(double w1, double w2, double h1, double h2, double originX, double originY, double needleDistance, string[] parts, int connectL, bool isLeftUp)
        {
            string pathStart = "", path="";
            double initOffX = 0;
            double shiftX = 0;
            int offset = 0;                         //偏移针距数
            string directionNext = "";
            int startX = 0;//X的起始点，0和1默认在80，其他每+1向左移动20单位
            //bool midLine = false;                   //判断是否走直线
            if (int.Parse(parts[0].Split('-')[0]) > int.Parse(parts[0].Split('-')[1]))
            {
                initOffX = -w1;
            }
            else if (int.Parse(parts[0].Split('-')[0]) < int.Parse(parts[0].Split('-')[1]))
            {
                initOffX = w1;
            }
            if (isLeftUp)
            {
                initOffX = initOffX * -1;
            }
            startX = int.Parse(parts[0].Split('-')[0]);
            if (initOffX <= 0)
            {
                startX = startX - 1;
            }

            //startX = startX < 2 ? 0 : (startX - 1);
            pathStart = $" M {connectL * needleDistance +  originX - startX * needleDistance + initOffX},{originY} ";

            for (int i = 0; i < parts.Length; i++)
            {
                int FB = int.Parse(parts[i].Split('-')[0]);     //ForeBed-NeedleBack  前针床针背
                int FF = int.Parse(parts[i].Split('-')[1]);     //ForeBed-NeedleFore  前针床针前
                int BB, BF;//A/B0-B中的B0,B
                if (i == parts.Length - 1)//最后一个
                {
                    BB = int.Parse(parts[0].Split('-')[0]);
                    BF = int.Parse(parts[0].Split('-')[1]);
                }
                else
                {
                    BB = int.Parse(parts[i + 1].Split('-')[0]);
                    BF = int.Parse(parts[i + 1].Split('-')[1]);
                }

                //校验parts[i]
                // 正则表达式匹配整数-整数的格式
                string pattern = @"^-?\d+\s*-\s*-?\d+$";
                if (!Regex.IsMatch(parts[i], pattern))
                {
                    MessageBox.Show($"第{i + 1}个数码:'{parts[i]}'格式错误");
                    return null;
                }
                offset = FF - BB;
                //形变
                double deta = w1;
                bool xb = false;//是否产生形变
                switch (FB - FF)
                {
                    case 0:
                        //midLine = true;
                        break;
                    case -1:
                        if (xb)
                        {
                            path += ClsSimulation2D.Path0_1B(w1, w2, h1, h2, deta);
                        }
                        else
                        {
                            if (!isLeftUp)
                            {
                                path += ClsSimulation2D.Path0_1(w1, w2, h1, h2);
                            }
                            else
                            {
                                path += ClsSimulation2D.Path1_0(w1, w2, h1, h2);
                            }
                        }
                        //midLine = false;
                        break;
                    case 1:
                        if (xb)
                        {
                            path += ClsSimulation2D.Path1_0B(w1, w2, h1, h2, deta);
                        }
                        else
                        {
                            if (!isLeftUp)
                            {
                                path += ClsSimulation2D.Path1_0(w1, w2, h1, h2);
                            }
                            else 
                            {
                                path += ClsSimulation2D.Path0_1(w1, w2, h1, h2);
                            }
                        }
                        //midLine = false;
                        break;
                    case <= -2:
                        if (!isLeftUp)
                        {
                            path += ClsSimulation2D.Path0_2(w1, w2, needleDistance, h1, h2, Math.Abs(FB - FF + 1));
                        }
                        else
                        {
                            path += ClsSimulation2D.Path2_0(w1, w2, needleDistance, h1, h2, Math.Abs(FB - FF + 1));
                        }
                        //midLine = false;
                        break;
                    case >= 2:
                        if (!isLeftUp)
                        {
                            path += ClsSimulation2D.Path2_0(w1, w2, needleDistance, h1, h2, FB - FF - 1);
                        }
                        else
                        {
                            path += ClsSimulation2D.Path0_2(w1, w2, needleDistance, h1, h2, 1);
                        }
                        
                        //midLine = false;
                        break;
                }
                if (isLeftUp)
                {
                    offset = offset * -1;
                }
                              
                if (i == 0 && FB == FF)
                {
                    bool differentnextRight = false;
                    int differentB = 0, differentF = 0;
                    for (int k = 1; k < i + parts.Length; k++)
                    {
                        if (parts[0] != parts[k])
                        {//找出下一个与第一个不一样的横列
                            differentB = int.Parse(parts[k].Split('-')[0]);
                            differentF = int.Parse(parts[k].Split('-')[1]);
                            if (differentB > differentF)
                            {
                                differentnextRight = true;
                            }
                            break;
                        }
                    }
                    if (!differentnextRight)
                    {
                        if (FF < differentB)
                        {
                            shiftX = -0.875 * needleDistance;
                        }
                        else
                        {
                            if ((differentB == differentF))
                            {
                                shiftX = -0.125 * needleDistance;
                            }
                            if ((differentB < differentF && FF == differentB))
                            {
                                shiftX = -0.875 * needleDistance;
                            }
                            if ((differentB < differentF && FF > differentB))
                            {
                                shiftX = -0.125 * needleDistance;
                            }
                        }
                    }
                    else
                    {
                        if (FF >= differentB)
                        {
                            shiftX = -0.125 * needleDistance;
                        }
                        else
                            shiftX = -0.875 * needleDistance;
                    }

					pathStart = $" M {originX - startX * needleDistance + connectL + initOffX + shiftX},{originY} ";
                    path += $"l {0},{-7}";
                    directionNext = shiftX == -2.5 ? "right" : "left";
                    //path += ClsSimulation2D.ExtendLine(BF, BB, needleDistance, NNB, NNF, FB, FF, offset, isRight, nextRight, nextNextRight);
                    //path += ClsSimulation2D.ExtendLine(BB, BF, needleDistance, NNB, NNF, i, parts, offset, isRight, nextRight, nextNextRight);
                    path += ClsSimulation2D.ExtendLine(FB, FF, needleDistance, i, parts, offset, directionNext,h1, out directionNext, isLeftUp);
                }
                else
                {
                    path += ClsSimulation2D.ExtendLine(FB, FF, needleDistance, i, parts, offset, directionNext, 14, out directionNext, isLeftUp);
                }
            }
            return pathStart + path;
        }
    }    
}
