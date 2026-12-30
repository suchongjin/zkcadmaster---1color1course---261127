using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Util
{
    public static partial class Extention
    {
        #region 转换bool
        public static bool ToBool(this string str)
        {
            return bool.Parse(str);
        }
        #endregion
    }
}
