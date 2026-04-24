using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MSP_ES
{
    class FailedEmailRecord
    {
        public int Id { get; set; }
        public int FailedCount { get; set; }
        public int SendMode { get; set; }
    }
}
