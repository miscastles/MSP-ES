using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MSP_ES
{
    public class UpdateStatus
    {
        public int Id { get; set; }
        public int? IsSent { get; set; }
        public int? SentMode { get; set; }
        public string SentDate { get; set; }
        public int? FailedCount { get; set; }
        public int? PermanentFail { get; set; }
        public string ErrorMessage { get; set; }
    }
}
