using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TestingSpareManagement.Models;
using TestingSpareManagement.ViewModels;


// Aliases to avoid SqlDbType conflict
using SqlDbType = System.Data.SqlDbType;
using CommandType = System.Data.CommandType;
using ParameterDirection = System.Data.ParameterDirection;

namespace TestingSpareManagement.Controllers
{
    public class MasterConnectorController : Controller
    {
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        public MasterConnectorController(
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _configuration = configuration;
            _environment = environment;
        }


        [HttpGet]
        public async Task<IActionResult> Index(
            int pageNumber = 1,
            int pageSize = 15)
        {
            const int recordsPerPage = 15;

            if (pageNumber < 1)
                pageNumber = 1;

            // Always display exactly 15 records per page.
            pageSize = recordsPerPage;

            var model = new MasterConnectorViewModel
            {
                CurrentPage = pageNumber,
                PageSize = pageSize
            };

            var result = await GetMasterConnectors(pageNumber, pageSize);

            model.Connectors = result.Connectors;
            model.TotalRecords = result.TotalRecords;

            if (model.TotalRecords > 0 && pageNumber > model.TotalPages)
            {
                return RedirectToAction(nameof(Index), new
                {
                    pageNumber = model.TotalPages
                });
            }

            await LoadProjects(model);
            await LoadTestingStations();

            return View(model);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(MasterConnectorViewModel model)
        {
            ValidateConnector(model);

            if (!ModelState.IsValid)
            {
                await LoadConnectorReport(model);
                return View("Index", model);
            }

            string? photoPath = null;

            if (model.PhotoFile != null && model.PhotoFile.Length > 0)
            {
                photoPath = await SavePhotoAsync(model.PhotoFile);

                if (!ModelState.IsValid)
                {
                    await LoadConnectorReport(model);
                    return View("Index", model);
                }
            }

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.InsertMasterConnector", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@StationProfile", SqlDbType.NVarChar, 100).Value =
                model.Connector.StationProfile.Trim();

            command.Parameters.Add("@ProjectCode", SqlDbType.NVarChar, 100).Value =
                string.IsNullOrWhiteSpace(model.Connector.ProjectCode)
                    ? DBNull.Value
                    : model.Connector.ProjectCode.Trim();


            command.Parameters.Add("@ConnectorCodeType", SqlDbType.NVarChar, 100).Value =
    string.IsNullOrWhiteSpace(model.Connector.ConnectorCodeType)
        ? string.Empty
        : model.Connector.ConnectorCodeType.Trim();

            command.Parameters.Add("@DescriptionPartNo", SqlDbType.NVarChar, 250).Value =
                model.Connector.DescriptionPartNo.Trim();

            command.Parameters.Add("@PhotoPath", SqlDbType.NVarChar, 500).Value =
                (object?)photoPath ?? DBNull.Value;

            command.Parameters.Add("@LifeCycleLimit", SqlDbType.NVarChar, 50).Value =
                (object?)model.Connector.LifeCycleLimit ?? DBNull.Value;

            command.Parameters.Add("@BaseStock", SqlDbType.Int).Value =
                model.Connector.BaseStock;

            command.Parameters.Add("@AlertThreshold", SqlDbType.Int).Value =
                model.Connector.AlertThreshold;

            var inr = command.Parameters.Add("@UnitCostINR", SqlDbType.Decimal);
            inr.Precision = 18;
            inr.Scale = 2;
            inr.Value = model.Connector.UnitCostINR;

            var cny = command.Parameters.Add("@UnitCostCNY", SqlDbType.Decimal);
            cny.Precision = 18;
            cny.Scale = 2;
            cny.Value = (object?)model.Connector.UnitCostCNY ?? DBNull.Value;

            command.Parameters.Add("@CreatedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "Connector saved successfully.";
            return RedirectToAction(nameof(Index), new
            {
                pageNumber = Math.Max(1, model.CurrentPage)
            });
        }

        [HttpGet]
        public async Task<IActionResult> Edit(
            int id,
            int pageNumber = 1,
            int pageSize = 15)
        {
            if (id <= 0)
            {
                return BadRequest();
            }

            var connector = await GetMasterConnectorById(id);

            if (connector == null)
            {
                TempData["ErrorMessage"] = "Connector not found.";
                return RedirectToAction(nameof(Index));
            }

            var model = new MasterConnectorViewModel();

            model.Connector = connector;
            model.CurrentPage = pageNumber;
            model.PageSize = 15;

            await LoadConnectorReport(model);
            await LoadProjects(model);
            await LoadTestingStations();

            return View("Index", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(MasterConnectorViewModel model)
        {
            ValidateConnector(model);

            if (model.Connector.Id <= 0)
            {
                ModelState.AddModelError("", "Invalid connector ID.");
            }

            if (!ModelState.IsValid)
            {
                await LoadConnectorReport(model);
                await LoadProjects(model);
                await LoadTestingStations();

                return View("Index", model);
            }

            string? photoPath = null;

            if (model.PhotoFile != null && model.PhotoFile.Length > 0)
            {
                photoPath = await SavePhotoAsync(model.PhotoFile);

                if (!ModelState.IsValid)
                {
                    await LoadConnectorReport(model);
                    await LoadProjects(model);
                    await LoadTestingStations();

                    return View("Index", model);
                }
            }

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.UpdateMasterConnector", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = model.Connector.Id;

            command.Parameters.Add("@StationProfile", SqlDbType.NVarChar, 100).Value =
                model.Connector.StationProfile.Trim();


            command.Parameters.Add("@ProjectCode", SqlDbType.NVarChar, 100).Value =
                string.IsNullOrWhiteSpace(model.Connector.ProjectCode)
                    ? DBNull.Value
                    : model.Connector.ProjectCode.Trim();


            command.Parameters.Add("@ConnectorCodeType", SqlDbType.NVarChar, 100).Value =
    string.IsNullOrWhiteSpace(model.Connector.ConnectorCodeType)
        ? string.Empty
        : model.Connector.ConnectorCodeType.Trim();

            command.Parameters.Add("@DescriptionPartNo", SqlDbType.NVarChar, 250).Value =
                model.Connector.DescriptionPartNo.Trim();

            command.Parameters.Add("@PhotoPath", SqlDbType.NVarChar, 500).Value =
                (object?)photoPath ?? DBNull.Value;

            command.Parameters.Add("@LifeCycleLimit", SqlDbType.NVarChar, 50).Value =
                (object?)model.Connector.LifeCycleLimit ?? DBNull.Value;

            command.Parameters.Add("@BaseStock", SqlDbType.Int).Value =
                model.Connector.BaseStock;

            command.Parameters.Add("@AlertThreshold", SqlDbType.Int).Value =
                model.Connector.AlertThreshold;

            var inr = command.Parameters.Add("@UnitCostINR", SqlDbType.Decimal);
            inr.Precision = 18;
            inr.Scale = 2;
            inr.Value = model.Connector.UnitCostINR;

            var cny = command.Parameters.Add("@UnitCostCNY", SqlDbType.Decimal);
            cny.Precision = 18;
            cny.Scale = 2;
            cny.Value = (object?)model.Connector.UnitCostCNY ?? DBNull.Value;

            command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "Connector updated successfully.";
            return RedirectToAction(nameof(Index), new
            {
                pageNumber = model.CurrentPage,
                pageSize = model.PageSize
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(
    int id,
    int pageNumber = 1)
        {
            if (id <= 0)
            {
                return BadRequest();
            }

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.DeleteMasterConnector", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;

            command.Parameters.Add("@ModifiedBy", SqlDbType.NVarChar, 100).Value =
                HttpContext.Session.GetString("EmployeeName") ?? "System";

            await connection.OpenAsync();
            await command.ExecuteNonQueryAsync();

            TempData["SuccessMessage"] = "Connector deleted successfully.";
            return RedirectToAction(nameof(Index), new
            {
                pageNumber = Math.Max(1, pageNumber)
            });
        }

        private async Task<(List<MasterConnector> Connectors, int TotalRecords)>
            GetMasterConnectors(int pageNumber, int pageSize)
        {
            var list = new List<MasterConnector>();
            int totalRecords = 0;

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.GetMasterConnectorReport", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@PageNumber", SqlDbType.Int).Value = pageNumber;
            command.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

            SqlParameter totalRecordsParameter = command.Parameters.Add("@TotalRecords", SqlDbType.Int);
            totalRecordsParameter.Direction = ParameterDirection.Output;

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                list.Add(MapConnector(reader));
            }

            await reader.CloseAsync();

            if (totalRecordsParameter.Value != DBNull.Value)
            {
                totalRecords = Convert.ToInt32(totalRecordsParameter.Value);
            }

            return (list, totalRecords);
        }

        private async Task<MasterConnector?> GetMasterConnectorById(int id)
        {
            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand("dbo.GetMasterConnectorById", connection);
            command.CommandType = CommandType.StoredProcedure;

            command.Parameters.Add("@Id", SqlDbType.Int).Value = id;

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                return MapConnector(reader);
            }

            return null;
        }


        private MasterConnector MapConnector(SqlDataReader reader)
        {
            return new MasterConnector
            {
                Id = Convert.ToInt32(reader["Id"]),

                StationProfile = reader["StationProfile"]?.ToString() ?? "",
                ProjectCode = reader["ProjectCode"] == DBNull.Value
                    ? ""
                    : reader["ProjectCode"].ToString() ?? "",

                ConnectorCodeType = reader["ConnectorCodeType"]?.ToString() ?? "",

                DescriptionPartNo = reader["DescriptionPartNo"]?.ToString() ?? "",

                PhotoPath = reader["PhotoPath"] == DBNull.Value
                    ? null
                    : reader["PhotoPath"].ToString(),

                LifeCycleLimit = reader["LifeCycleLimit"] == DBNull.Value
                    ? null
                    : reader["LifeCycleLimit"].ToString(),

                BaseStock = Convert.ToInt32(reader["BaseStock"]),

                AlertThreshold = Convert.ToInt32(reader["AlertThreshold"]),

                UnitCostINR = Convert.ToDecimal(reader["UnitCostINR"]),

                UnitCostCNY = reader["UnitCostCNY"] == DBNull.Value
                    ? null
                    : Convert.ToDecimal(reader["UnitCostCNY"]),

                StockStatus = reader["StockStatus"] == DBNull.Value
                    ? null
                    : reader["StockStatus"].ToString(),

                IsActive = reader["IsActive"] == DBNull.Value
                    ? true
                    : Convert.ToBoolean(reader["IsActive"]),

                CreatedBy = reader["CreatedBy"] == DBNull.Value
                    ? null
                    : reader["CreatedBy"].ToString(),

                CreatedDate = reader["CreatedDate"] == DBNull.Value
                    ? DateTime.MinValue
                    : Convert.ToDateTime(reader["CreatedDate"])
            };
        }


        private void ValidateConnector(MasterConnectorViewModel model)
        {
            if (model.Connector == null)
            {
                ModelState.AddModelError("", "Connector information is required.");
                return;
            }

            if (string.IsNullOrWhiteSpace(model.Connector.StationProfile))
                ModelState.AddModelError("Connector.StationProfile", "Testing Station Profile is required.");

            //if (string.IsNullOrWhiteSpace(model.Connector.ConnectorCodeType))
            //    ModelState.AddModelError("Connector.ConnectorCodeType", "Connector Code Type is required.");

            if (string.IsNullOrWhiteSpace(model.Connector.DescriptionPartNo))
                ModelState.AddModelError("Connector.DescriptionPartNo", "Description / Part No is required.");

            if (model.Connector.BaseStock < 0)
                ModelState.AddModelError("Connector.BaseStock", "Base stock cannot be negative.");

            if (model.Connector.AlertThreshold < 0)
                ModelState.AddModelError("Connector.AlertThreshold", "Alert threshold cannot be negative.");

            if (model.Connector.UnitCostINR < 0)
                ModelState.AddModelError("Connector.UnitCostINR", "Unit cost cannot be negative.");

            if (model.Connector.UnitCostCNY.HasValue && model.Connector.UnitCostCNY.Value < 0)
                ModelState.AddModelError("Connector.UnitCostCNY", "CNY cost cannot be negative.");
        }


        private async Task<string?> SavePhotoAsync(IFormFile photoFile)
        {
            const long maxSize = 5 * 1024 * 1024;

            if (photoFile.Length > maxSize)
            {
                ModelState.AddModelError("PhotoFile", "Image size cannot exceed 5 MB.");
                return null;
            }

            string[] allowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

            string extension = Path.GetExtension(photoFile.FileName).ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
            {
                ModelState.AddModelError("PhotoFile", "Only JPG, JPEG, PNG and WEBP images are allowed.");
                return null;
            }

            string uploadFolder = Path.Combine(_environment.WebRootPath, "uploads", "connectors");

            Directory.CreateDirectory(uploadFolder);

            string fileName = $"{Guid.NewGuid():N}{extension}";

            string filePath = Path.Combine(uploadFolder, fileName);

            await using FileStream stream = new FileStream(filePath, FileMode.CreateNew);

            await photoFile.CopyToAsync(stream);

            return $"/uploads/connectors/{fileName}";
        }

        private string GetConnectionString()
        {
            string? connectionString = _configuration.GetConnectionString("DefaultConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("DefaultConnection was not found.");
            }

            return connectionString;
        }


        private async Task LoadConnectorReport(
            MasterConnectorViewModel model)
        {
            int pageNumber = model.CurrentPage < 1
                ? 1
                : model.CurrentPage;

            const int pageSize = 15;

            model.CurrentPage = pageNumber;
            model.PageSize = pageSize;

            var result = await GetMasterConnectors(
                pageNumber,
                pageSize);

            model.Connectors = result.Connectors;
            model.TotalRecords = result.TotalRecords;

            if (model.TotalRecords > 0 &&
                model.CurrentPage > model.TotalPages)
            {
                model.CurrentPage = model.TotalPages;

                result = await GetMasterConnectors(
                    model.CurrentPage,
                    pageSize);

                model.Connectors = result.Connectors;
                model.TotalRecords = result.TotalRecords;
            }
        }



        private async Task LoadProjects(MasterConnectorViewModel model)
        {
            model.Projects = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand(@"
            SELECT ProjectCode
            FROM dbo.ProjectMaster
            WHERE IsActive = 1
            ORDER BY ProjectCode;", connection);

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string projectCode = reader["ProjectCode"]?.ToString() ?? "";

                if (!string.IsNullOrWhiteSpace(projectCode))
                {
                    model.Projects.Add(
                        new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                        {
                            Value = projectCode,
                            Text = projectCode
                        });
                }
            }
        }


        [HttpGet]
        public async Task<IActionResult> PurchaseHistory(int id)
        {
            if (id <= 0)
                return BadRequest("Invalid connector ID.");

            try
            {
                var connector = await GetMasterConnectorById(id);

                if (connector == null)
                    return NotFound("Connector not found.");

                var history = new List<object>();
                string connectionString = GetConnectionString();

                for (int year = 2000; year <= DateTime.Today.Year; year++)
                {
                    using SqlConnection connection = new SqlConnection(connectionString);

                    using SqlCommand command =
                        new SqlCommand("dbo.GetPrPoReport", connection);

                    command.CommandType = CommandType.StoredProcedure;

                    command.Parameters.Add("@Year", SqlDbType.Int).Value = year;
                    command.Parameters.Add("@PageNumber", SqlDbType.Int).Value = 1;
                    command.Parameters.Add("@PageSize", SqlDbType.Int).Value = 10000;

                    SqlParameter totalParam =
                        command.Parameters.Add("@TotalRecords", SqlDbType.Int);

                    totalParam.Direction = ParameterDirection.Output;

                    await connection.OpenAsync();

                    using SqlDataReader reader = await command.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        string projectCode =
                            reader["ProjectCode"]?.ToString()?.Trim() ?? "";

                        string assetTarget =
                            reader["AssetTarget"]?.ToString()?.Trim() ?? "";

                        if (!string.Equals(
                                projectCode,
                                connector.ProjectCode?.Trim(),
                                StringComparison.OrdinalIgnoreCase)
                            ||
                            !string.Equals(
                                assetTarget,
                                connector.DescriptionPartNo?.Trim(),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        history.Add(new
                        {
                            date = Convert.ToDateTime(reader["RequisitionDate"])
                                .ToString("yyyy-MM-dd"),

                            prNo = reader["PrNumber"]?.ToString() ?? "",

                            quantity = reader["Quantity"] == DBNull.Value
                                ? 0
                                : Convert.ToInt32(reader["Quantity"]),

                            totalCost = "₹" +
                                Convert.ToDecimal(reader["TotalCost"]).ToString("N2"),

                            status = reader["PoStatus"]?.ToString() ?? ""
                        });
                    }
                }

                return Json(history);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(
                    $"Master Connector PurchaseHistory failed for ID {id}: {ex}");

                return StatusCode(
                    500,
                    new { message = "Unable to load connector purchase history." });
            }
        }

        private async Task LoadTestingStations()
        {
            var stations = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();

            string connectionString = GetConnectionString();

            using SqlConnection connection = new SqlConnection(connectionString);

            using SqlCommand command = new SqlCommand(@"
        SELECT StationCode
        FROM dbo.TestingStation
        WHERE IsActive = 1
        ORDER BY StationCode;", connection);

            await connection.OpenAsync();

            using SqlDataReader reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                string stationCode = reader["StationCode"]?.ToString() ?? "";

                if (!string.IsNullOrWhiteSpace(stationCode))
                {
                    stations.Add(new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                    {
                        Value = stationCode,
                        Text = stationCode
                    });
                }
            }

            ViewBag.TestingStations = stations;
        }
    }
}