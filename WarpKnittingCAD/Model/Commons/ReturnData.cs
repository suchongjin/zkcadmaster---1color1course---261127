using Accord.Math.Distances;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WarpKnittingCAD.Model.Common
{
    [Serializable]
    public class ReturnData
    {
        public int Code { get; set; } = 200;

        public string Msg { get; set; } = "操作成功!";

        [JsonProperty("pagination")]
        public Pagination Pagination { get; set; }

        public dynamic Data { get; set; }

        public ReturnData()
        {
            Pagination = new Pagination();
            Code = 200;
            Msg = "操作成功!";
        }
    }
}
