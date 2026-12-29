using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TestingSpareManagement.Models;
using TestingSpareManagement.Services;

using SqlDbType = System.Data.SqlDbType;
using CommandType = System.Data.CommandType;

namespace TestingSpareManagement.Controllers
{
    public class BudgetController : Controller
    {
        private readonly IConfiguration _configuration;
        private const decimal INR_TO_RMB = 0.0858m;

        private readonly IWebHostEnvironment _environment;

        public BudgetController(IConfiguration configuration, IWebHostEnvironment environment)
        {
            _configuration = configuration;
            _environment = environment;
        }


        [HttpGet]
        public async Task<IActionResult> Index(int? year)
        {
            int activeYear = year ?? DateTime.Now.Year;

            var model = new BudgetExpenditureViewModel
            {
                ActiveYear = activeYear,
                MonthlyLedger = await GetBudgetLedger(activeYear)
            };

            BuildChartData(model);
            BuildSummaryCards(model);

            return View(model);
        }


        [HttpGet]
        public async Task<IActionResult> ExportExcel(int? year)
        {
            int activeYear = year ?? DateTime.Now.Year;
            var ledger = await GetBudgetLedger(activeYear);

            var bytes = BudgetReport.Excel(ledger, activeYear, INR_TO_RMB, FindLogo());

            string fileName = $"Budget_Report_{activeYear}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
            return File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }


        [HttpGet]
        public async Task<IActionResult> ExportPdf(int? year)
        {
            int activeYear = year ?? DateTime.Now.Year;
            var ledger = await GetBudgetLedger(activeYear);

            var logoPath = FindLogo();
            byte[]? logo = logoPath == null ? null : await System.IO.File.ReadAllBytesAsync(logoPath);

            var bytes = BudgetReport.Pdf(ledger, activeYear, INR_TO_RMB, logo);

            string fileName = $"Budget_Report_{activeYear}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
            return File(bytes, "application/pdf", fileName);
        }


        // wwwroot/images/Foxlink-logo.png
        private string? FindLogo()
        {
            var path = Path.Combine(_environment.WebRootPath, "images", "Foxlink-logo.png");
            return System.IO.File.Exists(path) ? path : null;
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateExpense(
    int year,
    int monthNumber,
    decimal allocatedBudgetINR,
    decimal actualExpensesINR)
        {
            if (year <= 0 || monthNumber < 1 || monthNumber > 12)
            {
                TempData["ErrorMessage"] = "Invalid month or year.";
                return RedirectToAction(nameof(Index), new { year });
            }

            if (allocatedBudgetINR < 0)
            {
                TempData["ErrorMessage"] = "Allocated budget cannot be negative.";
                return RedirectToAction(nameof(Index), new { year });
            }

            if (actualExpensesINR < 0)
            {
                TempData["ErrorMessage"] = "Expense cannot be negative.";
                return RedirectToAction(nameof(Index), new { year });
            }

            try
            {
                string conn = GetConnectionString();

                using SqlConnection connection = new SqlConnection(conn);

                using SqlCommand command =
                    new SqlCommand("dbo.UpdateBudgetExpense", connection);

                command.CommandType = CommandType.StoredProcedure;

                // Year
                command.Parameters.Add("@Year", SqlDbType.Int).Value = year;

                // Month
                command.Parameters.Add("@MonthNumber", SqlDbType.Int).Value = monthNumber;

                // Allocated Budget
                var budgetParam =
                    command.Parameters.Add("@AllocatedBudgetINR", SqlDbType.Decimal);

                budgetParam.Precision = 18;
                budgetParam.Scale = 2;
                budgetParam.Value = allocatedBudgetINR;

                // Actual Expense
                var expenseParam =
                    command.Parameters.Add("@ActualExpensesINR", SqlDbType.Decimal);

                expenseParam.Precision = 18;
                expenseParam.Scale = 2;
                expenseParam.Value = actualExpensesINR;

                // Exchange Rate
                var rateParam =
                    command.Parameters.Add("@ExchangeRate", SqlDbType.Decimal);

                rateParam.Precision = 10;
                rateParam.Scale = 4;
                rateParam.Value = 11.66m;

                // Modified By
                command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                    HttpContext.Session.GetString("EmployeeName") ?? "System";

                await connection.OpenAsync();

                await command.ExecuteNonQueryAsync();

                TempData["SuccessMessage"] =
                    $"Budget updated to ₹{allocatedBudgetINR:N2} and expense updated to ₹{actualExpensesINR:N2} successfully.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] =
                    $"Failed to update budget and expense: {ex.Message}";
            }

            return RedirectToAction(nameof(Index), new { year });
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateYearlyBudget(int year, decimal monthlyBudgetINR)
        {
            if (year <= 0)
            {
                TempData["ErrorMessage"] = "Invalid year.";
                return RedirectToAction(nameof(Index));
            }

            if (monthlyBudgetINR < 0)
            {
                TempData["ErrorMessage"] = "Budget cannot be negative.";
                return RedirectToAction(nameof(Index), new { year });
            }

            try
            {
                string conn = GetConnectionString();
                using SqlConnection connection = new SqlConnection(conn);
                using SqlCommand command = new SqlCommand("dbo.UpdateYearlyBudgetAllocation", connection);
                command.CommandType = CommandType.StoredProcedure;

                command.Parameters.Add("@Year", SqlDbType.Int).Value = year;

                var budgetParam = command.Parameters.Add("@MonthlyBudgetINR", SqlDbType.Decimal);
                budgetParam.Precision = 18; budgetParam.Scale = 2;
                budgetParam.Value = monthlyBudgetINR;

                command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                    HttpContext.Session.GetString("EmployeeName") ?? "System";

                await connection.OpenAsync();
                await command.ExecuteNonQueryAsync();

                TempData["SuccessMessage"] = $"Yearly budget updated to ₹{monthlyBudgetINR:N0} per month for {year}.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"Failed to update yearly budget: {ex.Message}";
            }

            return RedirectToAction(nameof(Index), new { year });
        }


        private async Task<List<MonthlyLedgerItem>> GetBudgetLedger(int year)
        {
            var list = new List<MonthlyLedgerItem>();

            try
            {
                string conn = GetConnectionString();
                using SqlConnection connection = new SqlConnection(conn);
                using SqlCommand command = new SqlCommand("dbo.GetBudgetLedgerByYear", connection);
                command.CommandType = CommandType.StoredProcedure;

                command.Parameters.Add("@Year", SqlDbType.Int).Value = year;

                var defaultBudget = command.Parameters.Add("@DefaultBudgetINR", SqlDbType.Decimal);
                defaultBudget.Precision = 18; defaultBudget.Scale = 2;
                defaultBudget.Value = 0m;

                await connection.OpenAsync();
                using SqlDataReader reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    list.Add(MapLedgerItem(reader));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading budget ledger: {ex.Message}");
                list = BuildFallbackLedger(year);
            }

            return list;
        }


        private List<MonthlyLedgerItem> BuildFallbackLedger(int year)
        {
            var months = new[]
            {
                "January", "February", "March", "April", "May", "June",
                "July", "August", "September", "October", "November", "December"
            };

            var list = new List<MonthlyLedgerItem>();

            for (int i = 0; i < months.Length; i++)
            {
                var budget = 200000m;
                var expense = 0m;

                list.Add(new MonthlyLedgerItem
                {
                    Id = i + 1,
                    Year = year,
                    MonthNumber = i + 1,
                    MonthName = months[i],
                    AllocatedBudgetINR = budget,
                    ActualExpensesINR = expense,
                    ActualExpensesRMB = expense * INR_TO_RMB,
                    IsActive = true,
                    CreatedDate = DateTime.Now
                });
            }

            return list;
        }


        private void BuildChartData(BudgetExpenditureViewModel model)
        {
            if (model.MonthlyLedger == null || !model.MonthlyLedger.Any()) return;

            var ordered = model.MonthlyLedger.OrderBy(x => x.MonthNumber).ToList();

            model.ChartLabels = ordered.Select(x => x.MonthName).ToList();
            model.ChartBudgetLine = ordered.Select(x => x.AllocatedBudgetINR).ToList();
            model.ChartActualExpenses = ordered.Select(x => x.ActualExpensesINR).ToList();
        }


        private void BuildSummaryCards(BudgetExpenditureViewModel model)
        {
            if (model.MonthlyLedger == null || !model.MonthlyLedger.Any()) return;

            decimal totalAlloc = 0;
            decimal totalExp = 0;
            decimal totalSaved = 0;
            bool anyBreached = false;

            foreach (var item in model.MonthlyLedger)
            {
                totalAlloc += item.AllocatedBudgetINR;
                totalExp += item.ActualExpensesINR;

                var balance = item.AllocatedBudgetINR - item.ActualExpensesINR;
                if (balance > 0) totalSaved += balance;
                else if (balance < 0) anyBreached = true;
            }

            model.TotalAllocatedBudget = totalAlloc;
            model.TotalAllocatedBudgetRMB = totalAlloc * INR_TO_RMB;

            model.CumulativeExpensesYTD = totalExp;
            model.CumulativeExpensesYTDRMB = totalExp * INR_TO_RMB;

            model.TotalCostSaved = totalSaved;
            model.TotalCostSavedRMB = totalSaved * INR_TO_RMB;

            model.BudgetAllocationHealth = anyBreached ? "BREACH DETECTED" : "STABLE CAPACITY";
        }


        private MonthlyLedgerItem MapLedgerItem(SqlDataReader reader)
        {
            return new MonthlyLedgerItem
            {
                Id = Convert.ToInt32(reader["Id"]),
                Year = Convert.ToInt32(reader["Year"]),
                MonthNumber = Convert.ToInt32(reader["MonthNumber"]),
                MonthName = reader["MonthName"]?.ToString() ?? "",
                AllocatedBudgetINR = Convert.ToDecimal(reader["AllocatedBudgetINR"]),
                ActualExpensesINR = Convert.ToDecimal(reader["ActualExpensesINR"]),
                ActualExpensesRMB = Convert.ToDecimal(reader["ActualExpensesRMB"]),
                IsActive = reader["IsActive"] == DBNull.Value ? true : Convert.ToBoolean(reader["IsActive"]),
                CreatedBy = reader["CreatedBy"] == DBNull.Value ? null : reader["CreatedBy"].ToString(),
                CreatedDate = reader["CreatedDate"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(reader["CreatedDate"]),
                ModifiedBy = reader["ModifiedBy"] == DBNull.Value ? null : reader["ModifiedBy"].ToString(),
                ModifiedDate = reader["ModifiedDate"] == DBNull.Value ? null : Convert.ToDateTime(reader["ModifiedDate"])
            };
        }


        private string GetConnectionString()
        {
            string? cs = _configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(cs))
                throw new InvalidOperationException("DefaultConnection was not found.");
            return cs;
        }
    }
}