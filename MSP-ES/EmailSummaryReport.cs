using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MSP_ES
{
    class EmailSummaryReport
    {
        public int TotalProcessed { get; set; }
        public int SuccessDelivered { get; set; }
        public int FailedDelivered { get; set; }
        public int InvalidEmails { get; set; }
    }
}
