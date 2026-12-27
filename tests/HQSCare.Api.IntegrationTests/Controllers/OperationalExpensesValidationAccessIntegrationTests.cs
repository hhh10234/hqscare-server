using System.Net;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OperationalExpensesValidationAccessIntegrationTests
{
    private static readonly string[] ExpectedExpenseCategories =
        ["Transport", "ExternalService", "EquipmentRental", "Other"];

    private static readonly string[] ExpectedExpenseDtoProperties =
    [
        "id",
        "expenseDate",
        "amount",
        "category",
        "note",
        "relatedCareTaskId",
        "relatedCareTaskType",
        "relatedCareTaskExecutionDate",
        "relatedZoneId",
        "relatedZoneName",
        "relatedCropSeasonId",
        "relatedCropSeasonName",
        "recentCorrections",
        "rowVersion"
    ];

    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp()
    {
        _disposables.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        foreach (var client in _disposables)
        {
            client.Dispose();
        }
        _disposables.Clear();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await TaskLaborCostTestData.DeleteVerifiedTasksAsync(_factory);
        await _factory.DisposeAsync();
    }

    private static async Task<JsonDocument> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var rawJson = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        });
        return doc;
    }

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response, string? field, string code)
    {
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var root = doc.RootElement;
        Assert.That(root.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True, "ProblemDetails must contain validationErrors.");
        var validationErrors = validationErrorsProp.EnumerateArray().ToList();
        if (field is null)
        {
            Assert.That(validationErrors.Any(e => e.GetProperty("code").GetString() == code), Is.True,
                $"Must have validation error with code '{code}'.");
        }
        else
        {
            var matchingError = validationErrors.FirstOrDefault(e =>
                string.Equals(e.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase));

            Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
                $"Must have validation error for field '{field}'.");
            Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(code));
        }
    }

    [Test]
    public async Task Create_MissingDateAmountOrCategory_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var missingDate = new
        {
            amount = 100000m,
            category = "Transport"
        };
        using (var res1 = await OperationalExpenseTestData.PostAsync(client, orchardId, missingDate))
        {
            await AssertValidationErrorAsync(res1, "expenseDate", "OperationalExpense.ExpenseDate.Required");
        }

        var missingAmount = new
        {
            expenseDate = "2026-11-10",
            category = "Transport"
        };
        using (var res2 = await OperationalExpenseTestData.PostAsync(client, orchardId, missingAmount))
        {
            await AssertValidationErrorAsync(res2, "amount", "OperationalExpense.Amount.Required");
        }

        var missingCategory = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m
        };
        using (var res3 = await OperationalExpenseTestData.PostAsync(client, orchardId, missingCategory))
        {
            await AssertValidationErrorAsync(res3, "category", "OperationalExpense.Category.Required");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_ZeroOrNegativeAmount_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var zeroAmount = new
        {
            expenseDate = "2026-11-10",
            amount = 0m,
            category = "Transport"
        };
        using (var res1 = await OperationalExpenseTestData.PostAsync(client, orchardId, zeroAmount))
        {
            await AssertValidationErrorAsync(res1, "amount", "OperationalExpense.Amount.OutOfRange");
        }

        var negativeAmount = new
        {
            expenseDate = "2026-11-10",
            amount = -1000m,
            category = "Transport"
        };
        using (var res2 = await OperationalExpenseTestData.PostAsync(client, orchardId, negativeAmount))
        {
            await AssertValidationErrorAsync(res2, "amount", "OperationalExpense.Amount.OutOfRange");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_AmountTooPreciseOrTooLarge_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var preciseAmount = new
        {
            expenseDate = "2026-11-10",
            amount = 100.005m,
            category = "Transport"
        };
        using (var res1 = await OperationalExpenseTestData.PostAsync(client, orchardId, preciseAmount))
        {
            await AssertValidationErrorAsync(res1, "amount", "OperationalExpense.Amount.OutOfRange");
        }

        var largeAmount = new
        {
            expenseDate = "2026-11-10",
            amount = 10000000000000000.00m,
            category = "Transport"
        };
        using (var res2 = await OperationalExpenseTestData.PostAsync(client, orchardId, largeAmount))
        {
            await AssertValidationErrorAsync(res2, "amount", "OperationalExpense.Amount.OutOfRange");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_NoteTooLong_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var longNote = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            note = new string('a', 501)
        };
        using (var res = await OperationalExpenseTestData.PostAsync(client, orchardId, longNote))
        {
            await AssertValidationErrorAsync(res, "note", "OperationalExpense.Note.TooLong");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_UnknownCategory_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        using (var fuelContent = new StringContent(
            """{"expenseDate":"2026-11-10","amount":100000,"category":"Fuel"}""",
            Encoding.UTF8, "application/json"))
        {
            using var resFuel = await client.PostAsync(OperationalExpenseTestData.ExpensesUrl(orchardId), fuelContent);
            await AssertValidationErrorAsync(resFuel, "category", "Common.InvalidInputType");
        }

        using (var intCatContent = new StringContent(
            """{"expenseDate":"2026-11-10","amount":100000,"category":99}""",
            Encoding.UTF8, "application/json"))
        {
            using var res99 = await client.PostAsync(OperationalExpenseTestData.ExpensesUrl(orchardId), intCatContent);
            await AssertValidationErrorAsync(res99, "category", "OperationalExpense.Category.InvalidValue");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_MalformedBody_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        using (var amountAbcContent = new StringContent(
            """{"expenseDate":"2026-11-10","amount":"abc","category":"Transport"}""",
            Encoding.UTF8, "application/json"))
        {
            using var resAmountAbc = await client.PostAsync(OperationalExpenseTestData.ExpensesUrl(orchardId), amountAbcContent);
            await AssertValidationErrorAsync(resAmountAbc, "amount", "Common.InvalidInputType");
        }

        using (var dateBadContent = new StringContent(
            """{"expenseDate":"2026-13-45","amount":100000,"category":"Transport"}""",
            Encoding.UTF8, "application/json"))
        {
            using var resDateBad = await client.PostAsync(OperationalExpenseTestData.ExpensesUrl(orchardId), dateBadContent);
            await AssertValidationErrorAsync(resDateBad, "expenseDate", "Common.InvalidInputType");
        }

        using (var brokenJsonContent = new StringContent(
            """{"amount": """,
            Encoding.UTF8, "application/json"))
        {
            using var resBroken = await client.PostAsync(OperationalExpenseTestData.ExpensesUrl(orchardId), brokenJsonContent);
            await AssertValidationErrorAsync(resBroken, null, "Common.InvalidJsonFormat");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_MultipleRelatedTargetsOrEmptyGuid_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var bodyTwo = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedZoneId = Guid.NewGuid(),
            relatedCropSeasonId = Guid.NewGuid()
        };
        using (var resTwo = await OperationalExpenseTestData.PostAsync(client, orchardId, bodyTwo))
        {
            await AssertValidationErrorAsync(resTwo, "relatedTarget", "OperationalExpense.RelatedTarget.MultipleNotAllowed");
        }

        var bodyThree = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedZoneId = Guid.NewGuid(),
            relatedCropSeasonId = Guid.NewGuid(),
            relatedCareTaskId = Guid.NewGuid()
        };
        using (var resThree = await OperationalExpenseTestData.PostAsync(client, orchardId, bodyThree))
        {
            await AssertValidationErrorAsync(resThree, "relatedTarget", "OperationalExpense.RelatedTarget.MultipleNotAllowed");
        }

        var bodyEmptyGuid = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedZoneId = Guid.Empty
        };
        using (var resEmptyGuid = await OperationalExpenseTestData.PostAsync(client, orchardId, bodyEmptyGuid))
        {
            await AssertValidationErrorAsync(resEmptyGuid, "relatedZoneId", "OperationalExpense.RelatedZoneId.InvalidValue");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_ZoneMissingOrFromAnotherOrchard_Returns404()
    {
        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardAId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerAId);

        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardBId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerBId);
        var zoneBId = await OperationalExpenseTestData.SeedZoneAsync(_factory, orchardBId);

        var randomZoneId = Guid.NewGuid();
        var bodyMissing = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedZoneId = randomZoneId
        };
        using var resMissing = await OperationalExpenseTestData.PostAsync(clientA, orchardAId, bodyMissing);
        using var docMissing = await AssertProblemAsync(resMissing, HttpStatusCode.NotFound, "Zone.NotFound");

        var bodyOther = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedZoneId = zoneBId
        };
        using var resOther = await OperationalExpenseTestData.PostAsync(clientA, orchardAId, bodyOther);
        using var docOther = await AssertProblemAsync(resOther, HttpStatusCode.NotFound, "Zone.NotFound");

        var rootMissing = docMissing.RootElement;
        var rootOther = docOther.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(rootOther.GetProperty("status").GetInt32(), Is.EqualTo(rootMissing.GetProperty("status").GetInt32()));
            Assert.That(rootOther.GetProperty("errorCode").GetString(), Is.EqualTo(rootMissing.GetProperty("errorCode").GetString()));
            Assert.That(rootOther.GetProperty("type").GetString(), Is.EqualTo(rootMissing.GetProperty("type").GetString()));
            Assert.That(rootMissing.GetProperty("title").GetString(), Is.EqualTo($"Zone with identifier '{randomZoneId}' was not found."));
            Assert.That(rootOther.GetProperty("title").GetString(), Is.EqualTo($"Zone with identifier '{zoneBId}' was not found."));
        });

        var writesA = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardAId, ownerAId);
        var writesB = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardBId, ownerBId);
        Assert.That(writesA, Is.EqualTo((0, 0)));
        Assert.That(writesB, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_CropSeasonMissingOrFromAnotherOrchard_Returns404()
    {
        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardAId, _, _, _, _) = await OperationalExpenseTestData.SeedOrchardWithSeasonAsync(_factory, ownerAId);

        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardBId, _, seasonBId, _, _) = await OperationalExpenseTestData.SeedOrchardWithSeasonAsync(_factory, ownerBId);

        var randomSeasonId = Guid.NewGuid();
        var bodyMissing = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedCropSeasonId = randomSeasonId
        };
        using var resMissing = await OperationalExpenseTestData.PostAsync(clientA, orchardAId, bodyMissing);
        using var docMissing = await AssertProblemAsync(resMissing, HttpStatusCode.NotFound, "CropSeason.NotFound");

        var bodyOther = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedCropSeasonId = seasonBId
        };
        using var resOther = await OperationalExpenseTestData.PostAsync(clientA, orchardAId, bodyOther);
        using var docOther = await AssertProblemAsync(resOther, HttpStatusCode.NotFound, "CropSeason.NotFound");

        var rootMissing = docMissing.RootElement;
        var rootOther = docOther.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(rootOther.GetProperty("status").GetInt32(), Is.EqualTo(rootMissing.GetProperty("status").GetInt32()));
            Assert.That(rootOther.GetProperty("errorCode").GetString(), Is.EqualTo(rootMissing.GetProperty("errorCode").GetString()));
            Assert.That(rootOther.GetProperty("type").GetString(), Is.EqualTo(rootMissing.GetProperty("type").GetString()));
            Assert.That(rootMissing.GetProperty("title").GetString(), Is.EqualTo($"Crop season with identifier '{randomSeasonId}' was not found."));
            Assert.That(rootOther.GetProperty("title").GetString(), Is.EqualTo($"Crop season with identifier '{seasonBId}' was not found."));
        });

        var writesA = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardAId, ownerAId);
        var writesB = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardBId, ownerBId);
        Assert.That(writesA, Is.EqualTo((0, 0)));
        Assert.That(writesB, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_CareTaskMissingOrFromAnotherOrchard_Returns404()
    {
        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardAId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerAId);

        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardBId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerBId);
        var taskBId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardBId, ownerBId, CareTaskStatus.Completed);

        var randomTaskId = Guid.NewGuid();
        var bodyMissing = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedCareTaskId = randomTaskId
        };
        using var resMissing = await OperationalExpenseTestData.PostAsync(clientA, orchardAId, bodyMissing);
        using var docMissing = await AssertProblemAsync(resMissing, HttpStatusCode.NotFound, "CareTask.NotFound");

        var bodyOther = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedCareTaskId = taskBId
        };
        using var resOther = await OperationalExpenseTestData.PostAsync(clientA, orchardAId, bodyOther);
        using var docOther = await AssertProblemAsync(resOther, HttpStatusCode.NotFound, "CareTask.NotFound");

        var rootMissing = docMissing.RootElement;
        var rootOther = docOther.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(rootOther.GetProperty("status").GetInt32(), Is.EqualTo(rootMissing.GetProperty("status").GetInt32()));
            Assert.That(rootOther.GetProperty("errorCode").GetString(), Is.EqualTo(rootMissing.GetProperty("errorCode").GetString()));
            Assert.That(rootOther.GetProperty("type").GetString(), Is.EqualTo(rootMissing.GetProperty("type").GetString()));
            Assert.That(rootMissing.GetProperty("title").GetString(), Is.EqualTo($"Care task with identifier '{randomTaskId}' was not found."));
            Assert.That(rootOther.GetProperty("title").GetString(), Is.EqualTo($"Care task with identifier '{taskBId}' was not found."));
        });

        var writesA = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardAId, ownerAId);
        var writesB = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardBId, ownerBId);
        Assert.That(writesA, Is.EqualTo((0, 0)));
        Assert.That(writesB, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_CancelledCareTask_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var cancelledTaskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Cancelled);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            relatedCareTaskId = cancelledTaskId
        };
        using var res = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        using var doc = await AssertProblemAsync(res, HttpStatusCode.Conflict, "OperationalExpense.RelatedCareTaskCancelled");

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Expenses_Anonymous_Returns401()
    {
        var randomOrchardId = Guid.NewGuid();
        var randomExpenseId = Guid.NewGuid();
        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport"
        };

        using (var postRes = await OperationalExpenseTestData.PostAsync(_client, randomOrchardId, body))
        {
            using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var getListRes = await _client.GetAsync(OperationalExpenseTestData.ExpensesUrl(randomOrchardId)))
        {
            using var docGetList = await AssertProblemAsync(getListRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }

        using (var getByIdRes = await _client.GetAsync(OperationalExpenseTestData.ExpenseUrl(randomOrchardId, randomExpenseId)))
        {
            using var docGetById = await AssertProblemAsync(getByIdRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        }
    }

    [Test]
    public async Task Expenses_CooperativeRepresentative_Returns403()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport"
        };

        using (var postRes = await OperationalExpenseTestData.PostAsync(coopClient, orchardId, body))
        {
            using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        using (var getListRes = await coopClient.GetAsync(OperationalExpenseTestData.ExpensesUrl(orchardId)))
        {
            using var docGetList = await AssertProblemAsync(getListRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        var randomExpenseId = Guid.NewGuid();
        using (var getByIdRes = await coopClient.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardId, randomExpenseId)))
        {
            using var docGetById = await AssertProblemAsync(getByIdRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        var writes = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Expenses_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardAId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerAId);

        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardBId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerBId);

        var missingOrchardId = Guid.NewGuid();
        var randomExpenseId = Guid.NewGuid();
        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport"
        };

        using var postB = await OperationalExpenseTestData.PostAsync(clientA, orchardBId, body);
        using var docPostB = await AssertProblemAsync(postB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var getListB = await clientA.GetAsync(OperationalExpenseTestData.ExpensesUrl(orchardBId));
        using var docGetListB = await AssertProblemAsync(getListB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var getByIdB = await clientA.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardBId, randomExpenseId));
        using var docGetByIdB = await AssertProblemAsync(getByIdB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var postMissing = await OperationalExpenseTestData.PostAsync(clientA, missingOrchardId, body);
        using var docPostMissing = await AssertProblemAsync(postMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var getListMissing = await clientA.GetAsync(OperationalExpenseTestData.ExpensesUrl(missingOrchardId));
        using var docGetListMissing = await AssertProblemAsync(getListMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var getByIdMissing = await clientA.GetAsync(OperationalExpenseTestData.ExpenseUrl(missingOrchardId, randomExpenseId));
        using var docGetByIdMissing = await AssertProblemAsync(getByIdMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        Assert.Multiple(() =>
        {
            Assert.That(docPostB.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(docPostMissing.RootElement.GetProperty("status").GetInt32()));
            Assert.That(docPostB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docPostMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docPostB.RootElement.GetProperty("type").GetString(), Is.EqualTo(docPostMissing.RootElement.GetProperty("type").GetString()));
            Assert.That(docPostB.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Member orchard with identifier '{orchardBId}' was not found."));
            Assert.That(docPostMissing.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Member orchard with identifier '{missingOrchardId}' was not found."));

            Assert.That(docGetListB.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(docGetListMissing.RootElement.GetProperty("status").GetInt32()));
            Assert.That(docGetListB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docGetListMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docGetListB.RootElement.GetProperty("type").GetString(), Is.EqualTo(docGetListMissing.RootElement.GetProperty("type").GetString()));
            Assert.That(docGetListB.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Member orchard with identifier '{orchardBId}' was not found."));
            Assert.That(docGetListMissing.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Member orchard with identifier '{missingOrchardId}' was not found."));

            Assert.That(docGetByIdB.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(docGetByIdMissing.RootElement.GetProperty("status").GetInt32()));
            Assert.That(docGetByIdB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docGetByIdMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docGetByIdB.RootElement.GetProperty("type").GetString(), Is.EqualTo(docGetByIdMissing.RootElement.GetProperty("type").GetString()));
            Assert.That(docGetByIdB.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Member orchard with identifier '{orchardBId}' was not found."));
            Assert.That(docGetByIdMissing.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Member orchard with identifier '{missingOrchardId}' was not found."));
        });

        var writesB = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardBId, ownerBId);
        var writesA = await OperationalExpenseTestData.CountWritesAsync(_factory, orchardAId, ownerAId);
        Assert.That(writesB, Is.EqualTo((0, 0)));
        Assert.That(writesA, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task GetById_ExpenseMissingOrFromAnotherOrchard_Returns404()
    {
        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardAId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerAId);

        var (clientB, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardBId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerBId);

        var bodyB = new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport"
        };
        using var createBRes = await OperationalExpenseTestData.PostAsync(clientB, orchardBId, bodyB);
        Assert.That(createBRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var expenseBId = await OperationalExpenseTestData.ReadCreatedIdAsync(createBRes);

        using var resOtherExpense = await clientA.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardAId, expenseBId));
        using var docOther = await AssertProblemAsync(resOtherExpense, HttpStatusCode.NotFound, "OperationalExpense.NotFound");

        var randomExpenseId = Guid.NewGuid();
        using var resMissingExpense = await clientA.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardAId, randomExpenseId));
        using var docMissing = await AssertProblemAsync(resMissingExpense, HttpStatusCode.NotFound, "OperationalExpense.NotFound");

        Assert.Multiple(() =>
        {
            Assert.That(docOther.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(docMissing.RootElement.GetProperty("status").GetInt32()));
            Assert.That(docOther.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docOther.RootElement.GetProperty("type").GetString(), Is.EqualTo(docMissing.RootElement.GetProperty("type").GetString()));
            Assert.That(docOther.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Operational expense with identifier '{expenseBId}' was not found."));
            Assert.That(docMissing.RootElement.GetProperty("title").GetString(), Is.EqualTo($"Operational expense with identifier '{randomExpenseId}' was not found."));
        });
    }

    [Test]
    public async Task GetList_InvalidDateRangeOrPaging_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var baseUrl = OperationalExpenseTestData.ExpensesUrl(orchardId);

        using (var res1 = await client.GetAsync($"{baseUrl}?fromDate=1999-12-31"))
        {
            await AssertValidationErrorAsync(res1, "fromDate", "OperationalExpense.FromDate.OutOfRange");
        }

        using (var res2 = await client.GetAsync($"{baseUrl}?toDate=2101-01-01"))
        {
            await AssertValidationErrorAsync(res2, "toDate", "OperationalExpense.ToDate.OutOfRange");
        }

        using (var res3 = await client.GetAsync($"{baseUrl}?fromDate=2026-11-10&toDate=2026-11-09"))
        {
            await AssertValidationErrorAsync(res3, "toDate", "OperationalExpense.ToDate.BeforeFromDate");
        }

        using (var res4 = await client.GetAsync($"{baseUrl}?pageNumber=0"))
        {
            await AssertValidationErrorAsync(res4, "pageNumber", "Common.PageNumber.OutOfRange");
        }

        using (var res5 = await client.GetAsync($"{baseUrl}?pageSize=101"))
        {
            await AssertValidationErrorAsync(res5, "pageSize", "Common.PageSize.OutOfRange");
        }

        using (var res6 = await client.GetAsync($"{baseUrl}?fromDate=abc"))
        {
            await AssertValidationErrorAsync(res6, "fromDate", "Common.InvalidInputType");
        }
    }

    [Test]
    public async Task Expenses_OpenApi_DeclaresOperationsSchemasAndErrors()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var paths = root.GetProperty("paths");
        var listAndCreatePath = paths.GetProperty("/api/orchards/{orchardId}/operational-expenses");
        var getListOperation = listAndCreatePath.GetProperty("get");
        var postCreateOperation = listAndCreatePath.GetProperty("post");

        Assert.Multiple(() =>
        {
            Assert.That(getListOperation.GetProperty("operationId").GetString(), Is.EqualTo("OperationalExpenses_GetList"));
            Assert.That(postCreateOperation.GetProperty("operationId").GetString(), Is.EqualTo("OperationalExpenses_Create"));
        });

        var postResponses = postCreateOperation.GetProperty("responses");
        var resp201 = postResponses.GetProperty("201");
        var content201 = resp201.GetProperty("content").GetProperty("application/json");
        var schema201 = content201.GetProperty("schema");
        Assert.Multiple(() =>
        {
            Assert.That(schema201.TryGetProperty("$ref", out var refProp) && refProp.GetString()!.EndsWith("CreateOperationalExpenseResponse", StringComparison.Ordinal),
                Is.True, "Response 201 schema must reference CreateOperationalExpenseResponse.");
            Assert.That(postResponses.TryGetProperty("409", out _), Is.True, "POST must declare 409 response.");
            Assert.That(postResponses.TryGetProperty("415", out _), Is.True, "POST must declare 415 response.");
        });

        var getByIdPath = paths.GetProperty("/api/orchards/{orchardId}/operational-expenses/{expenseId}");
        var getByIdOperation = getByIdPath.GetProperty("get");
        Assert.That(getByIdOperation.GetProperty("operationId").GetString(), Is.EqualTo("OperationalExpenses_GetById"));

        var schemas = root.GetProperty("components").GetProperty("schemas");
        var categorySchema = schemas.GetProperty("ExpenseCategory");
        var categoryEnumValues = categorySchema.GetProperty("enum").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToList();
        Assert.That(categoryEnumValues, Is.EquivalentTo(ExpectedExpenseCategories));

        var dtoSchema = schemas.GetProperty("OperationalExpenseResponse");
        var dtoProperties = dtoSchema.GetProperty("properties").EnumerateObject()
            .Select(p => p.Name)
            .ToList();
        Assert.That(dtoProperties, Is.EquivalentTo(ExpectedExpenseDtoProperties));

        var catalogElement = root.GetProperty("x-error-catalog");
        var catalogRaw = catalogElement.GetRawText();
        Assert.Multiple(() =>
        {
            Assert.That(catalogRaw, Does.Contain("OperationalExpense.RelatedCareTaskCancelled"));
            Assert.That(catalogRaw, Does.Contain("OperationalExpense.Amount.OutOfRange"));
            Assert.That(catalogRaw, Does.Contain("OperationalExpense.RelatedTarget.MultipleNotAllowed"));
        });
    }
}
