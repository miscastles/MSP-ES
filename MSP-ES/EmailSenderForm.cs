using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Mail;
using System.Windows.Forms;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Data;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Next.Services;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System.Threading;
using System.Text;
using System.Diagnostics;
using Newtonsoft.Json;

namespace MSP_ES
{
    public partial class EmailSenderForm : Form
    {
        private readonly Config config;
        private Emailer Gmail;

        private bool _lastLogWasError = false;
        private readonly string logFile;

        private bool _isLogClearSchedulerActive = false;
        private bool _hasClearedLogsToday = false;
        private DateTime _logClearLastDate = DateTime.MinValue;

        private bool _isFailedEmailSchedulerActive = false;
        private bool _hasSentFailedReportToday = false;
        private DateTime _failedReportLastDate = DateTime.MinValue;

        private bool isScheduleActive = false;
        private bool isRunTimeRunning = false;
        private bool hasStartedToday = false;
        private bool hasStoppedToday = false;
        private DateTime lastCheckDate = DateTime.MinValue;

        public EmailSenderForm()
        {
            InitializeComponent();
            config = new Config();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            MailCredentials();
            logFile = Path.Combine(config.LogsDefaultPath, "App.log");
            this.Text = $"{this.Text} - v{Application.ProductVersion}";
        }


        private TimeSpan ReportScheduleSending => config.ReportSendingSchedule;
        private string connString => config.ConnString;
        private string attachmentFolder => config.AttachmentFolder;
        private string ReportFolderPath => config.ReportsFolderPath;
        private string strProcedure => config.Procedure;
        private string smtpUser => config.SmtpUser;
        private string smtpPass => config.SmtpPass;
        private string smtpHost => config.SmtpHost;
        private int smtpPort => config.SmtpPort;
        private bool smtpSSL => config.EnableSsl;
        private string SendingTime => config.SendingInterval;
        private string CheckingTime => config.CheckingInterval;
        private TimeSpan LogsClearSchedule => config.LogClearTime;
        private string EmailCc => config.EmailCc;
        private string EmailBcc => config.EmailBcc;
        private string ReportEmailTo => config.ReportEmailTo;
        private string ReportEmailCc => config.ReportCcTo;
        private string ReportEmailBcc => config.ReportBccTo;
        private TimeSpan StartAtTime => config.StartAtSchedule;
        private TimeSpan StopAtTime => config.StopAtSchedule;



        private void MailCredentials()
        {
            Gmail = new Emailer(
                smtpHost, 
                smtpPort,
                smtpHost, 
                993,
                smtpUser, 
                smtpPass,
                smtpUser, 
                "System Mailer",
                TimeSpan.FromSeconds(30),
                maxRetries: 3,
                rateLimitPerSecond: 5,
                logger: msg => Log(msg)
            );
        }

        private async void btnStart_Click(object sender, EventArgs e)
        {
            isScheduleActive = !isScheduleActive;

            btnStart.Text = isScheduleActive ? "Stop" : "Start";

            if (isScheduleActive)
            {
                hasStartedToday = false;
                hasStoppedToday = false;

                if (!isRunTimeRunning)
                    await StartRunTime();
            }
            else
            {
                if (isRunTimeRunning)
                    StopRunTime();

                Log("Schedule runtime stopped");
            }
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            lbLogs.Items.Clear();
            Log("Logs cleared");
        }

        private void btnConfig_Click(object sender, EventArgs e)
        {
            new SettingsForm().ShowDialog();
        }


        // Checker
        private async Task CheckApplicationSchedule()
        {
            DateTime now = DateTime.Now;
            TimeSpan currentTime = now.TimeOfDay;

            // Safer daily reset
            if (now.Date != lastCheckDate)
            {
                hasStartedToday = false;
                hasStoppedToday = false;
                lastCheckDate = now.Date;
                Log("Daily schedule reset");
            }

            // START
            if (!hasStartedToday &&
                currentTime.Hours == StartAtTime.Hours &&
                currentTime.Minutes == StartAtTime.Minutes &&
                currentTime.Seconds == StartAtTime.Seconds)
            {
                if (!isRunTimeRunning)
                {
                    await StartRunTime();
                    hasStartedToday = true;
                    Log("Auto-started at scheduled time");
                }
            }

            // STOP
            if (!hasStoppedToday &&
                currentTime.Hours == StopAtTime.Hours &&
                currentTime.Minutes == StopAtTime.Minutes &&
                currentTime.Seconds == StopAtTime.Seconds)
            {
                if (isRunTimeRunning)
                {
                    StopRunTime();
                    hasStoppedToday = true;
                    Log("Auto-stopped at scheduled time");
                }
            }
        }

        private async Task CheckFailedEmailSchedule()
        {
            var now = DateTime.Now;

            // Daily reset
            if (now.Date != _failedReportLastDate)
            {
                _hasSentFailedReportToday = false;
                _failedReportLastDate = now.Date;
            }

            var time = now.TimeOfDay;

            if (!_hasSentFailedReportToday &&
                time.Hours == ReportScheduleSending.Hours &&
                time.Minutes == ReportScheduleSending.Minutes &&
                time.Seconds == ReportScheduleSending.Seconds)
            {
                try
                {
                    Log("Scheduled Report sending started ...", false);

                     await SendFailedEmailsAsync();



                    _hasSentFailedReportToday = true;
                }
                catch (Exception ex)
                {
                    Log($"Failed Report sending error: {ex.Message}", true);
                }
            }
        }

        private void CheckLogSchedule()
        {
            var now = DateTime.Now;

            // Reset daily flag
            if (now.Date != _logClearLastDate)
            {
                _hasClearedLogsToday = false;
                _logClearLastDate = now.Date;
            }

            var currentTime = now.TimeOfDay;

            if (!_hasClearedLogsToday &&
                currentTime.Hours == LogsClearSchedule.Hours &&
                currentTime.Minutes == LogsClearSchedule.Minutes &&
                currentTime.Seconds == LogsClearSchedule.Seconds)
            {
                try
                {
                    Log("Start Clearing Logs");

                    if (File.Exists(logFile))
                    {
                        string backupFile = Path.Combine(
                            Path.GetDirectoryName(logFile),
                            $"Logs_{DateTime.Now:yyyy_MM_dd}.txt"
                        );

                        File.Copy(logFile, backupFile, true);
                        File.WriteAllText(logFile, string.Empty);

                        Log($"Logs backed up to {backupFile} and cleared successfully.");
                    }
                    else
                    {
                        Log("No log file found to clear.");
                    }

                    _hasClearedLogsToday = true;
                }
                catch (Exception ex)
                {
                    Log($"Error clearing logs: {ex.Message}\n{ex.StackTrace}", true);
                }
            }
        }


        // Helpers
        private bool TryParseInterval(string input, out int milliseconds)
        {
            milliseconds = 0;
            if (string.IsNullOrWhiteSpace(input)) return false;

            input = input.Trim().ToLowerInvariant();

            double value;
            string s = input;

            if (input.EndsWith("s"))
            {
                s = input.Substring(0, input.Length - 1);
                if (!double.TryParse(s, out value)) return false;
                milliseconds = (int)(value * 1000);  
            }
            else if (input.EndsWith("m"))
            {
                s = input.Substring(0, input.Length - 1);
                if (!double.TryParse(s, out value)) return false;
                milliseconds = (int)(value * 60 * 1000); 
            }
            else if (input.EndsWith("h"))
            {
                s = input.Substring(0, input.Length - 1);
                if (!double.TryParse(s, out value)) return false;
                milliseconds = (int)(value * 60 * 60 * 1000);
            }
            else
            {
                return false; // no unit
            }

            return milliseconds >= 1000;
        }

        string CombineEmails(string primary, string secondary, string tertiary)
        {
            return string.Join(", ",
                new[] { primary, secondary, tertiary }
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .SelectMany(x => x.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
            );
        }


        // Emailer
        private async Task SendScheduledEmailsAsync()
        {
            var q = GetScheduledEmails()
                    .Where(x => !string.IsNullOrEmpty(x.Email))
                    .ToList();

            if (q.Count == 0) return;

            foreach (var r in q)
            {
                try
                {
                    var p =
                        r.SendMode == 0 ? new { s = "Daily Report", b = "<h3>Daily Report</h3>" } :
                        r.SendMode == 1 ? new { s = "Monthly Billing Statement", b = "<h3>Monthly Billing Statement</h3>" } :
                        r.SendMode == 2 ? new
                        {
                            s = $"Reminder: POS Terminal Rental Due in 2 Months ({r.Tid})",
                            b = GetMailScheduleHtmlBody(r.ClientName, r.Tid.ToString(), r.InstallDate, r.DueDate, r.AmountDue, "Metrobank", 60)
                        } :
                        r.SendMode == 3 ? new
                        {
                            s = $"Statement of Account (SOA) – Due in 45 Days ({r.Tid})",
                            b = GetMailScheduleHtmlBody(r.ClientName, r.Tid.ToString(), r.InstallDate, r.DueDate, r.AmountDue, "Metrobank", 45)
                        } :
                        null;

                    if (p == null) continue;

                    var a = r.SendMode != 2 ? (GetAttachments(r.Tid) ?? new string[0]) : new string[0];
                    int attachmentCount = a.Length;

                    var result = await Gmail.SendAsync(
                                  to: r.Email,
                                  subject: p.s,
                                  htmlBody: p.b,
                                  plainTextBody: null,
                                  cc: CombineEmails(null, EmailCc, null),
                                  bcc: CombineEmails(null, EmailBcc, null),
                                  replyTo: null,
                                  attachments: a.Where(File.Exists).ToArray()
                              );

                    if (result.Success)
                    {
                        await MarkAsSent(r.Id, r.Tid, a.Length, r.FailedCount, r.SendMode);                     
                    }
                    else
                    {
                        await MarkAsFailed(r.Id, r.Tid, result.Message, r.FailedCount, r.SendMode);
                    }
                }
                catch (SmtpFailedRecipientException ex)
                {
                    await MarkAsFailed(r.Id, r.Tid, ex.Message, r.FailedCount, r.SendMode);
                }
                catch (SmtpException ex)
                {
                    await MarkAsFailed(r.Id, r.Tid, ex.Message, r.FailedCount, r.SendMode);
                }
                catch (Exception ex)
                {
                    await MarkAsFailed(r.Id, r.Tid, ex.Message, r.FailedCount, r.SendMode);
                }
                
            }
        }

        private async Task SendFailedEmailsAsync()
        {
            try
            {
                var mode60 = 2;
                var mode45 = 3;

                var reports60 = GetFailedEmailsInfo(mode60);
                var reports45 = GetFailedEmailsInfo(mode45);

                var summary60 = GetFailedEmailsSummary(mode60);
                var summary45 = GetFailedEmailsSummary(mode45);

                var htmlBody = GetFailedEmailHtmlBody(summary60, summary45);

                var attachments = new List<string>();

                if (reports60.Count > 0)
                {
                    var bytes60 = GenerateFailedEmailExcelReport(reports60);
                    var path60 = Path.Combine(ReportFolderPath, "60_Days_Email_Report.xlsx");
                    File.WriteAllBytes(path60, bytes60);
                    attachments.Add(path60);
                }

                if (reports45.Count > 0)
                {
                    var bytes45 = GenerateFailedEmailExcelReport(reports45);
                    var path45 = Path.Combine(ReportFolderPath, "45_Days_Email_Report.xlsx");
                    File.WriteAllBytes(path45, bytes45);
                    attachments.Add(path45);
                }

                if (attachments.Count == 0)
                {
                    Log("No records found for both reminder types.");
                }

                Log("Email report created successfully.");

                await Gmail.SendAsync(
                    to: ReportEmailTo,
                    subject: "Email Delivery Notification",
                    htmlBody: htmlBody,
                    plainTextBody: null,
                    cc: ReportEmailCc,
                    bcc: ReportEmailBcc,
                    replyTo: null,
                    attachments: attachments.ToArray()
                );

                Log("Email report sent successfully.");

                /*
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                    Log($"Temporary Excel file deleted: {tempFile}", false);
                }*/
            }
            catch (Exception ex)
            {
                Log($"(SendFailedEmails): Error in Report email sending: {ex.Message}", true);
            }
        }

        public async Task CheckBounceEmails()
        {
            try
            {
                Log($"Failed email check started at {DateTime.Now:HH:mm:ss}");

                var bounces = await Gmail.GetBouncedEmailsAsync(daysBack: 7);
                if (bounces.Count == 0)
                {
                    //Log("No new bounced emails found.");
                    return;
                }

                //Log($"Found {bounces.Count} bounced email(s)");

                foreach (var bounce in bounces)
                {
                    try
                    {
                        string failedEmail = bounce.Email;
                        string reason = bounce.Reason;
                        var bounceType = bounce.BounceType;

                        var result = await ConnectionRetryAsync(async c =>
                        {
                            using (var cmd = c.CreateCommand())
                            {
                                cmd.CommandText = @"
                                SELECT id, failed_count, tid,
                                    CASE
                                        WHEN frequency = 1 AND (sent_date IS NULL OR sent_date < CURDATE()) THEN 0
                                        WHEN frequency = 30 AND due_date = DATE_ADD(CURDATE(), INTERVAL 7 DAY) THEN 1
                                        WHEN frequency = 365 AND DATEDIFF(due_date, CURDATE()) BETWEEN 46 AND 62 THEN 2
                                        WHEN frequency = 365 AND DATEDIFF(due_date, CURDATE()) BETWEEN 7 AND 45 THEN 3
                                        ELSE NULL
                                    END AS send_mode
                                FROM tblmailschedule
                                WHERE LOWER(email) = @email OR id = @verpId
                                LIMIT 1";

                                var verp = Regex.Match(failedEmail, @"bounces\+(\d+)@");
                                if (verp.Success)
                                {
                                    cmd.Parameters.AddWithValue("@verpId", int.Parse(verp.Groups[1].Value));
                                    cmd.Parameters.AddWithValue("@email", "dummy");
                                }
                                else
                                {
                                    cmd.Parameters.AddWithValue("@email", failedEmail.ToLower());
                                    cmd.Parameters.AddWithValue("@verpId", 0);
                                }

                                using (var r = await cmd.ExecuteReaderAsync())
                                {
                                    if (!r.Read()) return null;
                                    return new
                                    {
                                        Id = r.GetInt32(0),
                                        Failed = r.GetInt32(1),
                                        Tid = r.GetInt32(2),
                                        Mode = r.IsDBNull(3) ? 0 : r.GetInt32(3)
                                    };
                                }
                            }
                        });

                        if (result == null)
                        {
                            Log($"Bounce emails found but no record: {failedEmail} | Type: {bounceType}");
                            continue;
                        }

                        int dbId = result.Id;
                        int currentFailed = result.Failed;
                        int tid = result.Tid;
                        int mode = result.Mode;

                        string displayReason;
                        switch (bounceType)
                        {
                            case Emailer.BounceType.HardBounce:
                                displayReason = "Invalid Email";
                                break;
                            case Emailer.BounceType.SpamComplaint:
                                displayReason = "Marked as Spam";
                                break;
                            case Emailer.BounceType.SoftBounce_FullInbox:
                                displayReason = "Mailbox Full";
                                break;
                            case Emailer.BounceType.SoftBounce_Temporary:
                                displayReason = "Temporary Failure";
                                break;
                            default:
                                displayReason = "Unknown Bounce";
                                break;
                        }

                        if (bounceType == Emailer.BounceType.HardBounce || bounceType == Emailer.BounceType.SpamComplaint)
                        {
                            await MarkAsFailed(dbId, tid, $"Reason: {displayReason}", currentFailed, mode);
                        }
                        else
                        {
                            await MarkAsFailed(dbId, tid, $"Reason: {displayReason}", currentFailed, mode);
                        }

                    }
                    catch (Exception ex)
                    {
                        Log($"Error processing Bounce emails {bounce.Email}: {ex.Message}", true);
                    }
                }

                Log("Bounce email checking completed.");
            }
            catch (Exception ex)
            {
                Log($"Bounce email checker failed: {ex.Message}", true);
            }
        }


        // Reports
        public void StartFailedEmailSchedule()
        {
            if (_isFailedEmailSchedulerActive)
                return;

            _isFailedEmailSchedulerActive = true;

            _hasSentFailedReportToday = false;

            tmFailedEmailScheduler.Start();

            Log("Failed email scheduler started.");
        }

        public void StopFailedEmailSchedule()
        {
            tmFailedEmailScheduler.Stop();

            _isFailedEmailSchedulerActive = false;

            Log("Failed email scheduler stopped.", false);
        }

        private static string ExtractFailedEmail(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;

            // Simple regex for email addresses
            var match = Regex.Match(body, @"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}");
            return match.Success ? match.Value : null;
        }


        // Data
        private List<ScheduledEmail> GetScheduledEmails()
        {
            var list = new List<ScheduledEmail>();
            using (var cn = new MySqlConnection(connString))
            {
                try
                {
                    cn.Open();
                    using (var cmd = new MySqlCommand(strProcedure, cn))
                    {
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@p_Action", "View");
                        cmd.Parameters.AddWithValue("@p_Search", "Billing-Schedule");
                        cmd.Parameters.Add("@p_Value", MySqlDbType.JSON).Value = DBNull.Value;

                        using (var dr = cmd.ExecuteReader())
                        {
                            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < dr.FieldCount; i++)
                                map[dr.GetName(i)] = i;

                            Func<string, int> col = name => map.ContainsKey(name) ? map[name] : -1;
                            Func<int, bool> exists = idx => idx >= 0 && !dr.IsDBNull(idx);

                            while (dr.Read())
                            {
                                list.Add(new ScheduledEmail
                                {
                                    Id = exists(col("id")) ? dr.GetInt32(col("id")) : 0,
                                    Tid = exists(col("tid")) ? dr.GetInt64(col("tid")) : 0L,
                                    SendMode = exists(col("send_mode")) ? dr.GetInt32(col("send_mode")) : 0,
                                    Email = exists(col("email")) ? dr.GetString(col("email")) : null,
                                    ClientName = exists(col("merchant_name")) ? dr.GetString(col("merchant_name")) : null,
                                    AmountDue = exists(col("amount_due")) ? dr.GetDecimal(col("amount_due")) : 0m,
                                    InstallDate = exists(col("install_date")) ? dr.GetDateTime(col("install_date")) : DateTime.MinValue,
                                    DueDate = exists(col("due_date")) ? dr.GetDateTime(col("due_date")) : DateTime.MinValue,
                                    Cc = exists(col("cc")) ? dr.GetString(col("cc")) : null,
                                    FailedCount = exists(col("failed_count")) ? dr.GetInt32(col("failed_count")) : 0,
                                    PermanentFail = exists(col("permanent_fail")) ? dr.GetBoolean(col("permanent_fail")) : false,
                                    IsSentToday = exists(col("is_sent")) ? dr.GetBoolean(col("is_sent")) : false
                                });
                            }
                        }
                    }
                }
                catch (Exception ex) { Log($"(GetScheduledEmails): Load data error: {ex.Message}", true); }
            }
            return list;
        }

        private List<ScheduledReport> GetFailedEmailsInfo(int mode)
        {
            if (mode != 2 && mode != 3)
                throw new ArgumentOutOfRangeException(nameof(mode));

            var list = new List<ScheduledReport>();

            using (var cn = new MySqlConnection(connString))
            {
                try
                {
                    cn.Open();
                    using (var cmd = new MySqlCommand(strProcedure, cn))
                    {
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@p_Action", "Report");
                        cmd.Parameters.AddWithValue("@p_Search", "Failed-Email-Info");
                        cmd.Parameters.Add("@p_Value", MySqlDbType.JSON).Value = $"{{\"Id\":{mode}}}";

                        using (var dr = cmd.ExecuteReader())
                        {
                            var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < dr.FieldCount; i++)
                                colMap[dr.GetName(i)] = i;

                            bool ColumnExists(string name) => colMap.ContainsKey(name);

                            while (dr.Read())
                            {
                                list.Add(new ScheduledReport
                                {
                                    Line = ColumnExists("Line") && !dr.IsDBNull(colMap["Line"]) ? Convert.ToInt32(dr["Line"]) : 0,
                                    TID = ColumnExists("TID") && !dr.IsDBNull(colMap["TID"]) ? dr["TID"].ToString() : null,
                                    Merchant_Name = ColumnExists("Merchant_Name") && !dr.IsDBNull(colMap["Merchant_Name"]) ? dr["Merchant_Name"].ToString() : null,
                                    Email = ColumnExists("Email") && !dr.IsDBNull(colMap["Email"]) ? dr["Email"].ToString() : null,
                                    Failed_Count = ColumnExists("Failed_Count") && !dr.IsDBNull(colMap["Failed_Count"]) ? Convert.ToInt32(dr["Failed_Count"]) : 0,
                                    Error_Message = ColumnExists("Error_Message") && !dr.IsDBNull(colMap["Error_Message"]) ? dr["Error_Message"].ToString() : null,
                                    Last_Attempt = ColumnExists("Last_Attempt") && !dr.IsDBNull(colMap["Last_Attempt"]) ? dr["Last_Attempt"].ToString() : null,
                                    Ada_Type = ColumnExists("Ada_Type") && !dr.IsDBNull(colMap["Ada_Type"]) ? dr["Ada_Type"].ToString() : null,
                                    Reminder_Type = ColumnExists("Reminder_Type") && !dr.IsDBNull(colMap["Reminder_Type"]) ? dr["Reminder_Type"].ToString() : null,
                                    Contact_Person = ColumnExists("Contact_Person") && !dr.IsDBNull(colMap["Contact_Person"]) ? dr["Contact_Person"].ToString() : null,
                                    Contact_No = ColumnExists("Contact_No") && !dr.IsDBNull(colMap["Contact_No"]) ? dr["Contact_No"].ToString() : null
                                });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"(GetFailedEmailsInfo): Load data error: {ex.Message}", true);
                    throw;
                }
            }

            return list;
        }

        private EmailSummaryReport GetFailedEmailsSummary(int mode)
        {
            if (mode != 2 && mode != 3)
                throw new ArgumentOutOfRangeException(nameof(mode));

            var result = new EmailSummaryReport();

            using (var cn = new MySqlConnection(connString))
            {
                try
                {
                    cn.Open();
                    using (var cmd = new MySqlCommand(strProcedure, cn))
                    {
                        cmd.CommandType = CommandType.StoredProcedure;
                        cmd.Parameters.AddWithValue("@p_Action", "Report");
                        cmd.Parameters.AddWithValue("@p_Search", "Failed-Email-Summary");
                        cmd.Parameters.Add("@p_Value", MySqlDbType.JSON).Value = $"{{\"Id\":{mode}}}";

                        using (var dr = cmd.ExecuteReader())
                        {
                            if (dr.HasRows && dr.Read())
                            {
                                var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < dr.FieldCount; i++)
                                    colMap[dr.GetName(i)] = i;

                                bool HasCol(string name) => colMap.ContainsKey(name);

                                result.TotalProcessed =
                                    HasCol("TotalProcessed") && !dr.IsDBNull(colMap["TotalProcessed"])
                                    ? Convert.ToInt32(dr["TotalProcessed"])
                                    : 0;

                                result.SuccessDelivered =
                                    HasCol("SuccessDelivered") && !dr.IsDBNull(colMap["SuccessDelivered"])
                                    ? Convert.ToInt32(dr["SuccessDelivered"])
                                    : 0;

                                result.FailedDelivered =
                                    HasCol("FailedDelivered") && !dr.IsDBNull(colMap["FailedDelivered"])
                                    ? Convert.ToInt32(dr["FailedDelivered"])
                                    : 0;

                                result.InvalidEmails =
                                    HasCol("InvalidEmails") && !dr.IsDBNull(colMap["InvalidEmails"])
                                    ? Convert.ToInt32(dr["InvalidEmails"])
                                    : 0;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"Load summary error: {ex.Message}", true);
                    throw;
                }
            }

            return result;
        }


        // Attachments
        private byte[] GenerateFailedEmailExcelReport(List<ScheduledReport> reports)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using (var package = new ExcelPackage())
            {
                var ws = package.Workbook.Worksheets.Add("Details");

                var properties = typeof(ScheduledReport).GetProperties();
                int colCount = properties.Length;

                int startRow = 2; // B2
                int startCol = 2;

                // ===== TITLE =====
                ws.Cells[startRow, startCol].Value = "Summary of Email Deliveries";
                ws.Cells[startRow, startCol, startRow, startCol + colCount - 1].Merge = true;
                ws.Cells[startRow, startCol].Style.Font.Bold = true;
                ws.Cells[startRow, startCol].Style.Font.Size = 14;
                ws.Cells[startRow, startCol].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                ws.Cells[startRow, startCol].Style.VerticalAlignment = ExcelVerticalAlignment.Center;

                // ===== HEADERS =====
                int headerRow = startRow + 1;
                for (int i = 0; i < colCount; i++)
                {
                    var cell = ws.Cells[headerRow, startCol + i];
                    cell.Value = properties[i].Name;
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    cell.Style.Fill.BackgroundColor.SetColor(Color.LightGray);
                    cell.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

                    var border = cell.Style.Border;
                    border.Top.Style = ExcelBorderStyle.Thin;
                    border.Bottom.Style = ExcelBorderStyle.Thin;
                    border.Left.Style = ExcelBorderStyle.Thin;
                    border.Right.Style = ExcelBorderStyle.Thin;
                }

                // ===== DATA =====
                int dataRow = headerRow + 1;
                foreach (var r in reports)
                {
                    for (int i = 0; i < colCount; i++)
                    {
                        var cell = ws.Cells[dataRow, startCol + i];
                        cell.Value = properties[i].GetValue(r);

                        var border = cell.Style.Border;
                        border.Top.Style = ExcelBorderStyle.Thin;
                        border.Bottom.Style = ExcelBorderStyle.Thin;
                        border.Left.Style = ExcelBorderStyle.Thin;
                        border.Right.Style = ExcelBorderStyle.Thin;
                    }
                    dataRow++;
                }

                int lastRow = dataRow - 1;
                int lastCol = startCol + colCount - 1;

                ws.Cells[startRow, startCol, lastRow, lastCol].AutoFitColumns();
                ws.Cells[startRow, startCol, lastRow, lastCol].Style.Border.BorderAround(ExcelBorderStyle.Thick);

                return package.GetAsByteArray();
            }
        }

        private string[] GetAttachments(long tid)
        {
            if (!Directory.Exists(attachmentFolder))
            {
                Log($"Folder missing: {attachmentFolder}", true);
                return new string[0];
            }

            string tidStr = tid.ToString();
            var files = Directory.GetFiles(attachmentFolder)
                        .Where(f =>
                        {
                            var name = Path.GetFileName(f);
                            var match = Regex.Match(name, @"\d+");
                            return match.Success && match.Value == tidStr;
                        })
                        .ToArray();

            return files;
        }


        // Body
        private string GetFailedEmailHtmlBody(EmailSummaryReport data1, EmailSummaryReport data2)
        {
            return $@"
                <!DOCTYPE html>
                <html>
                <head>
                    <meta charset='UTF-8'>
                    <title>Failed Email Report</title>
                    <style>
                        body {{
                            font-family: Arial, Helvetica, sans-serif;
                            font-size: 16px;
                            color: #333333;
                        }}
                        h2 {{
                            color: #2F4F4F;
                        }}
                        p {{
                            margin: 0 0 10px 0;
                        }}
                        table {{
                            border-collapse: collapse;
                            width: 30%;
                            margin-top: 10px;
                        }}
                        th, td {{
                            border: 1px solid #cccccc;
                            padding: 8px;
                            text-align: left;
                        }}
                        th {{
                            background-color: #f2f2f2;
                        }}
                        .footer {{
                            margin-top: 20px;
                            font-size: 12px;
                            color: #777777;
                        }}
                    </style>
                </head>
                <body>

                <b>Good day,</b>
                <br>
                <br>
                <p>Please be advised that email deliveries were monitored during the reporting period. 
                A summary is provided below for management information and reference. The detailed report is attached for further review.</p>
                <br>
                <b>Summary Report:</b>
                <br>
                <p>60 - Day Period</p>
                <table>
                    <tr>
                        <th>Description</th>
                        <th>Count</th>
                    </tr>
                    <tr>
                        <td>Total Emails Processed</td>
                        <td><b>{data1.TotalProcessed:N0}</b></td>
                    </tr>
                    <tr>
                        <td>Successfully Delivered</td>
                        <td><b>{data1.SuccessDelivered:N0}</b></td>
                    </tr>
                    <tr>
                        <td>Total Failed Email Deliveries</td>
                        <td><b>{data1.FailedDelivered:N0}</b></td>
                    </tr>
                    <tr>
                        <td>Invalid Email Addresses</td>
                        <td><b>{data1.InvalidEmails:N0}</b></td>
                    </tr>
                </table>

                <br>
                <p>45 - Day Period</p>
                <table>
                    <tr>
                        <th>Description</th>
                        <th>Count</th>
                    </tr>
                    <tr>
                        <td>Total Emails Processed</td>
                        <td><b>{data2.TotalProcessed:N0}</b></td>
                    </tr>
                    <tr>
                        <td>Successfully Delivered</td>
                        <td><b>{data2.SuccessDelivered:N0}</b></td>
                    </tr>
                    <tr>
                        <td>Total Failed Email Deliveries</td>
                        <td><b>{data2.FailedDelivered:N0}</b></td>
                    </tr>
                    <tr>
                        <td>Invalid Email Addresses</td>
                        <td><b>{data2.InvalidEmails:N0}</b></td>
                    </tr>
                </table>

                <div class='footer'>
                This is an automated message. Please do not reply directly to this email.
                </div>

                </body>
                </html>";
        }

        private string GetMailScheduleHtmlBody(
        string clientName,
        string tid,
        DateTime installDate,
        DateTime dueDate,
        decimal amountDue,
        string acquiring_bank = null,
        int reminderType = 60)
        {
            string title = reminderType == 60
                ? "Upcoming Reminder: POS Terminal Rental Due in 2 Months"
                : "Upcoming Reminder: POS Terminal Rental Due Soon (45-Day Notice)";

            string dueInText = reminderType == 60 ? "two months" : "45 days";

            // Main HTML Template
            string html = @"
                    <!DOCTYPE html>
                    <html lang='en'>
                    <head>
                        <meta charset='UTF-8'>
                        <meta name='viewport' content='width=device-width, initial-scale=1.0'>
                        <title>Castles Technology - Rental Reminder</title>
                        <style>
                            body { 
                                margin: 0; 
                                padding: 0; 
                                background: #f0f2f5; 
                                font-family: 'Segoe UI', Arial, sans-serif; 
                            }
                            table { 
                                border-collapse: collapse; 
                                width: 100%; 
                            }
                            .container { 
                                max-width: 1200px !important;   /* WIDER */
                                width: 100% !important; 
                                margin: 20px auto; 
                                background: #ffffff; 
                                border-radius: 16px; 
                                overflow: hidden; 
                                box-shadow: 0 15px 40px rgba(0,0,0,0.12); 
                                border: 1px solid #ddd;
                            }
                            .header { 
                                background: White; 
                                padding: 10px 50px; 
                                text-align: left; 
                            }
                            .header img { 
                                height: 160px;          /* BIGGER LOGO */
                                width: auto; 
                            }
                            .title { 
                                background: #f0f2f5; 
                                color: black; 
                                padding: 20px; 
                                text-align: center; 
                                font-size: 26px;        /* BIGGER TITLE */
                                font-weight: bold; 
                            }
                            .content { 
                                padding: 35px 50px;     /* MORE SPACING */
                                font-size: 19px;        /* BIGGER TEXT */
                                line-height: 1.8; 
                            }
                            .highlight { 
                                color: #e74c3c; 
                                font-weight: bold; 
                                font-size: 20px; 
                            }
                            table.info { 
                                width: 65%; 
                                margin: 45px 0; 
                                font-size: 18px;        /* BIGGER TABLE TEXT */
                                border: 2px solid #003087; 
                                border-radius: 12px; 
                                overflow: hidden; 
                            }
                            th { 
                                background: #003087; 
                                color: white; 
                                padding: 25px; 
                                text-align: left; 
                                font-weight: bold; 
                            }
                            td { 
                                padding: 20px; 
                                background: #f8fbff; 
                                border-bottom: 1px solid #ddd; 
                            }
                            .amount { 
                                color: #e74c3c; 
                                font-weight: bold; 
                                font-size: 20px !important;   /* HUGE AMOUNT */
                            }
                            .due { 
                                color: #e74c3c; 
                                font-weight: bold; 
                                font-size: 20px; 
                            }
                            .footer { 
                                background: #2c3e50; 
                                color: #bdc3c7; 
                                padding: 45px; 
                                text-align: center; 
                                font-size: 18px; 
                            }
                            .footer a { color: #3498db; text-decoration: none; }

                            /* RESPONSIVE */
                            @media only screen and (max-width: 820px) {
                                .container { max-width: 95% !important; }
                                .content { padding: 40px 30px !important; }
                                table.info, th, td { font-size: 18px !important; }
                                .amount { font-size: 24px !important; }
                            }
                            @media only screen and (max-width: 480px) {
                                .title { font-size: 22px !important; }
                                .content { padding: 30px 20px !important; font-size: 17px !important; }
                                table.info { font-size: 16px !important; }
                            }
                        </style>
                    </head>
                    <body>
                        <center>
                            <table role='presentation' class='container'>
                                <tr>
                                    <td class='header'>
						     <img src='https://citas.com.ph/msp/msp/msp/assets/img/castlestechnology_hd.png' alt='CASTLES TECHNOLOGY'/>
                                    </td>
                                </tr>
                                <tr>
                                    <td class='title'>" + title + @"</td>
                                </tr>
                                <tr>
                                    <td class='content'>
                                        <p>Dear <strong>" + clientName + @"</strong>,</p>
                            
                                        <p>We hope you are doing well.</p>
                            
                                        <p>This is a friendly reminder that your 
                                        <span class='highlight'>12-month advance payment</span>
                                        for your POS terminal is approaching it's renewal period  
					                    in the next <strong>" + dueInText + @"</strong>.</p>
                            
                                        <table class='info'>
                                            <tr><th>Acquiring Bank</th>        <td>"+ acquiring_bank + @"</td></tr>
                                            <tr><th>Merchant TID</th>          <td><strong>" + tid + @"</strong></td></tr>
                                            <tr><th>Date of Installation</th>   <td>" + installDate.ToString("MMMM dd, yyyy") + @"</td></tr>
                                            <tr><th>Due Date</th>              <td class='due'>" + dueDate.ToString("MMMM dd, yyyy") + @"</td></tr>
                                            <tr><th>Amount Due</th>            <td class='amount'>₱" + amountDue.ToString("N2") + @"</td></tr>
                                        </table>
                            
                                        <p>To avoid any service interruption, please settle the amount on or before the due date. 
                                        If you need an updated invoice or clarification regarding your rental schedule, feel free to contact us.</p>

                                        <p><b><i>Please disregard this reminder if payment has already been made.</i></b></p>

                                        <p>
                                            For billing concerns, you may contact us through the following:<br>
                                            Contact: CITAS Collection Department<br>
                                            Email:&nbsp;<a href='mailto:CITASBilling@castech.asia'>CITASBilling@castech.asia</a><br>
                                            Contact Number: 0961-651-6168<br>
                                        </p>
                            
                                        <p>Warm regards,<br>
                                        <strong>CASTLES INTL TECHNOLOGY AND SERVICES PHILS., INC.</strong></p>
                                    </td>
                                </tr>
                                <tr>
                                    <td class='footer'>
                                        © 2025 Castles Technology Philippines. All rights reserved.<br>
                                        This is an automated reminder • Please do not reply to this email
                                    </td>
                                </tr>
                            </table>
                        </center>
                    </body>
                    </html>";

            //Debug.WriteLine(html);

            return html;
        }


        // Connection
        private async Task<bool> UpdateSendingStatusAsync(MySqlConnection conn, UpdateStatus payload)
        {
            if (payload == null || payload.Id == 0)
            {
                Log("Invalid payload");
                return false;
            }

                const string sql = @"
                    UPDATE tblmailschedule
                    SET
                        is_sent        = @IsSent,
                        `mode`         = @SentMode,
                        sent_date      = @SentDate,
                        failed_count   = @FailedCount,
                        permanent_fail = @PermanentFail,
                        error_msg      = @ErrorMessage,
                        last_attempt   = NOW()
                    WHERE Id = @Id;
                ";

            using (var cmd = new MySqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@Id", payload.Id);
                cmd.Parameters.AddWithValue("@IsSent", payload.IsSent.HasValue ? (object)payload.IsSent.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@SentMode", payload.SentMode.HasValue ? (object)payload.SentMode.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@SentDate", string.IsNullOrEmpty(payload.SentDate) ? (object)DBNull.Value : payload.SentDate);
                cmd.Parameters.AddWithValue("@FailedCount", payload.FailedCount.HasValue ? (object)payload.FailedCount.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@PermanentFail", payload.PermanentFail.HasValue ? (object)payload.PermanentFail.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@ErrorMessage", payload.ErrorMessage ?? (object)DBNull.Value);

                int rows = await cmd.ExecuteNonQueryAsync();

                if (rows > 0)
                {
                    //Log($"UpdateSendingStatusAsync: Updated {rows} row(s) for ID {payload.Id}");
                    return true;
                }
                else
                {
                    //Log($"UpdateSendingStatusAsync: No row updated for ID {payload.Id}");
                    return false;
                }
            }
        }

        private async Task<T> ConnectionRetryAsync<T>(Func<MySqlConnection, Task<T>> operation, int maxAttempts = 4)
        {
            Exception lastError = null;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                using (var conn = new MySqlConnection(connString))
                {
                    try
                    {
                        await conn.OpenAsync();
                        var result = await operation(conn);
                        return result;
                    }
                    catch (Exception ex) when (IsTransientMySqlError(ex))
                    {
                        lastError = ex;

                        Log($"Attempting reconnection {attempt + 1}/{maxAttempts}: {ex.Message}");

                        if (attempt < maxAttempts - 1)
                            await Task.Delay(1000 * (attempt + 1));
                    }
                }
            }

            Log($"Connection failed after {maxAttempts} attempts: {lastError?.Message}");
            return default(T);
        }

        private static bool IsTransientMySqlError(Exception ex)
        {
            if (ex is MySqlException mysqlEx)
            {
                // Common transient errors
                return mysqlEx.Number == 0 ||                    // Connection lost
                       mysqlEx.Number == 1042 ||                 // Unable to connect
                       mysqlEx.Number == 1043 ||                 // Bad handshake
                       mysqlEx.Number == 1045 ||                 // Access denied (sometimes transient)
                       mysqlEx.Number == 1053 ||                 // Server shutdown
                       mysqlEx.Number == 2002 ||                 // Can't connect to server
                       mysqlEx.Number == 2003 ||                 // Can't connect to MySQL server
                       mysqlEx.Number == 2006 ||                 // Server has gone away
                       mysqlEx.Number == 2013 ||                 // Lost connection during query
                       mysqlEx.Message.Contains("Timeout") ||
                       mysqlEx.Message.Contains("connection") ||
                       mysqlEx.Message.Contains("unable to connect");
            }

            return ex.Message.Contains("connection") ||
                   ex.Message.Contains("timeout");
        }


        // Status
        private async Task MarkAsFailed(int id, long tid, string error, int currentFailedCount, int mode)
        {
            int newCount = currentFailedCount + 1;
            bool isPermanent = newCount >= 3;

            var payload = new UpdateStatus
            {
                Id = id,
                IsSent = 0,
                SentMode = mode,
                FailedCount = newCount,
                PermanentFail = isPermanent ? 1 : 0,
                ErrorMessage = error?.Length > 500 ? error.Substring(0, 500) : error
            };

            bool success = await ConnectionRetryAsync(c => UpdateSendingStatusAsync(c, payload));

            if (success)
            {
                if (isPermanent)
                    Log($"Permanent fail → ID: {id} / TID: {tid} | Attempt {newCount}/3 | {error}", true);
                else
                    Log($"Failed sent → ID: {id} / TID: {tid} | Attempt {newCount}/3 | {error}", true);
            }
            else
            {
                Log($"Critical: Failed to update status for ID {id} after retries!", true);
            }
        }

        private async Task MarkAsSent(int id, long tid, int length, int currentFailedCount, int mode)
        {
            var payload = new UpdateStatus
            {
                Id = id,
                IsSent = 1,
                SentMode = mode,
                SentDate = DateTime.Today.ToString("yyyy-MM-dd"),
                FailedCount = currentFailedCount,
                PermanentFail = 0,
                ErrorMessage = null
            };

            bool success = await ConnectionRetryAsync(c => UpdateSendingStatusAsync(c, payload));

            if (success)
                Log($"Attachment - TID: {tid} | File's: {length}");
            else
                Log($"Failed to mark as sent for ID {id}", true);
        }


        // Logs
        private void listBox1_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;

            string s = lbLogs.Items[e.Index].ToString();
            bool isError = s.StartsWith("[ERROR]");

            e.DrawBackground();
            e.Graphics.DrawString(
                s,
                e.Font,
                new SolidBrush(isError ? Color.Red : Color.Navy),
                e.Bounds.X + 2,
                e.Bounds.Y);
            e.DrawFocusRectangle();
        }

        private void Log(string message, bool isError = false)
        {
            string timestamp = DateTime.Now.ToString("MM-dd-yyyy HH:mm:ss");
            string prefix = isError ? "[ERROR] " : "[INFO] ";
            string fullMessage = $"{prefix}{message} ─ {timestamp}";

            const int maxLineLength = 88;
            var lines = new List<string>();

            string remaining = fullMessage;
            while (remaining.Length > maxLineLength)
            {
                int breakIndex = remaining.LastIndexOf(' ', maxLineLength);
                if (breakIndex <= 0) breakIndex = maxLineLength;

                lines.Add(remaining.Substring(0, breakIndex).Trim());
                remaining = "    " + remaining.Substring(breakIndex).Trim();
            }
            lines.Add(remaining.Trim());

            _lastLogWasError = isError;

            Action addLog = () =>
            {
                foreach (string line in lines)
                {
                    int index = lbLogs.Items.Add(line);
                    lbLogs.Tag = isError;
                }
                lbLogs.Items.Add("");
                lbLogs.TopIndex = lbLogs.Items.Count - 1;
            };

            if (lbLogs.InvokeRequired)
                lbLogs.Invoke(addLog);
            else
                addLog();

            // Write to file
            try
            {
                var dir = Path.GetDirectoryName(logFile);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                File.AppendAllText(
                    logFile,
                    fullMessage + Environment.NewLine + Environment.NewLine,
                    Encoding.UTF8
                );
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }


        // Logs Schedule
        public void StartClearLogsSchedule()
        {
            if (_isLogClearSchedulerActive)
                return;

            _hasClearedLogsToday = false;
            _logClearLastDate = DateTime.MinValue;

            tmLogClearScheduler.Start();
            _isLogClearSchedulerActive = true;

            Log($"Clear Logs schedule started ");

        }

        public void StopClearLogsSchedule()
        {
            tmLogClearScheduler.Stop();
            _isLogClearSchedulerActive = false;

            Log("Clear Logs Schedule stopped");
        }


        // Main Process
        private async Task StartRunTime()
        {
            if (isRunTimeRunning) return;

            isRunTimeRunning = true;
            Log("Application Started");

            if (btnStart.InvokeRequired)
                btnStart.Invoke(new MethodInvoker(() => btnStart.Text = "Stop"));
            else
                btnStart.Text = "Stop";

            await StartProcess();
        }

        private void StopRunTime()
        {
            if (!isRunTimeRunning) return;

            isRunTimeRunning = false;
            Log("Application Stopped");

            if (btnStart.InvokeRequired)
                btnStart.Invoke(new MethodInvoker(() => btnStart.Text = "Start"));
            else
                btnStart.Text = "Start";

            StopProcess();
        }

        private async Task StartProcess()
        {
            if (!TryParseInterval(SendingTime.Trim(), out int sendMs) || sendMs < 15000) // min 5seconds
            {
                MessageBox.Show("Invalid Send interval!\n\nExamples: 15s, 2m, 1.5h", "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!TryParseInterval(CheckingTime.Trim(), out int bounceMs) || bounceMs < 5000) // min 10seconds
            {
                MessageBox.Show("Bounce interval too short or invalid!\n\nExamples: 5s, 2m, 1.5h", "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (sendMs <= bounceMs)
            {
                MessageBox.Show("Send interval must be LONGER than Bounce checking interval!", "Invalid Configuration", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            Log($"Application Start Schedule: {DateTime.Today.Add(StartAtTime):hh:mm tt}");
            Log($"Application Stop Schedule: {DateTime.Today.Add(StopAtTime):hh:mm tt}");
            Log($"Sending email every: {SendingTime}");
            Log($"Sending email reports schedule: {DateTime.Today.Add(ReportScheduleSending):hh:mm tt}");
            Log($"Bounce emails checking every: {CheckingTime}");
            Log($"Clearing Logs schedule: {DateTime.Today.Add(LogsClearSchedule):hh:mm tt}");

            StartClearLogsSchedule();
            StartFailedEmailSchedule();

            await InitialSending(sendMs, bounceMs);

        }

        private void StopProcess()
        {
            tmScheduler.Stop();
            tmBounceChecker.Stop();
            StopClearLogsSchedule();
            StopFailedEmailSchedule();
        }

        private async Task InitialSending(int sendMs, int bounceMs)
        {
            // Send Initial Emails
            Log($"Initial Sending Emails Started");
            await SendScheduledEmailsAsync();

            // Start Scheduled Sending Emails
            tmScheduler.Interval = sendMs;
            tmScheduler.Start();

            tmBounceChecker.Interval = bounceMs;
            tmBounceChecker.Start();
            Log($"Initial Sending Emails Completed");
        }


        // Timers
        private async void tmScheduler_Tick(object sender, EventArgs e)
        {
            tmScheduler.Stop();

            try
            {
                await SendScheduledEmailsAsync();
                //Log($"[DEBUG] - Email Sending Checked");
            }
            catch (Exception ex)
            {
                Log($"Sending Error: {ex.Message}", true);
            }
            finally
            {
                tmScheduler.Start();
            }
        }

        private async void tmBounceChecker_Tick(object sender, EventArgs e)
        {
            tmBounceChecker.Stop();

            try
            {
                await CheckBounceEmails();
                //Log($"[DEBUG] - Bounce Email Checked");
            }
            catch (Exception ex)
            {
                Log($"Bounce email check error: {ex.Message}", true);
            }
            finally
            {
                tmBounceChecker.Start();
            }
        }

        private async void tmAutoTimeScheduler_Tick(object sender, EventArgs e)
        {
            if (!isScheduleActive) return;
            await CheckApplicationSchedule();        
        }

        private async void tmFailedEmailScheduler_Tick(object sender, EventArgs e)
        {
            if (!_isFailedEmailSchedulerActive) return;
            await CheckFailedEmailSchedule();
        }

        private void tmLogClearScheduler_Tick(object sender, EventArgs e)
        {
            if (!_isLogClearSchedulerActive) return;
            CheckLogSchedule();
        }

    }
}