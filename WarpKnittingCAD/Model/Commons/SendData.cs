#nullable enable
using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace WarpKnittingCAD.Model.Common
{
    [Serializable]
    public class SendData<T> where T : class, new()
    {
        public string Msg { get; set; }

        [JsonProperty("pagination")]
        public Pagination Pagination { get; set; }

        /// <summary>
        /// 查询条件类
        /// </summary>
        public object SearchModel { get; set; }

        public T? Data { get; set; }

        public List<T> ListData { get; set; }

        public long Id { get; set; }
        public List<long> Ids { get; set; }

        public SendData()
        {
            Pagination = new Pagination();
            Ids = new List<long>();
        }

        public ReturnData ToReturnData()
        {
            ReturnData rd = new ReturnData();
            return rd;
        }
    }
}
