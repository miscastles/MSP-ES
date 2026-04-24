using System;

namespace MSP_ES
{
    class ScheduledReport
    {
        public int Line { get; set; }               
        public string TID { get; set; }          
        public string Merchant_Name { get; set; }  
        public string Email { get; set; }         
        public int Failed_Count { get; set; }        
        public string Error_Message { get; set; }     
        public string Last_Attempt { get; set; }    
        public string Ada_Type { get; set; }         
        public string Reminder_Type { get; set; }    
        public string Contact_Person { get; set; }   
        public string Contact_No { get; set; }
    }
}
