using System.Text.Json;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Endpoints;

[TestFixture]
public class OpenApiContractFixtureTests
{
    private static readonly IReadOnlyDictionary<string, ExpectedOperationContract> FixtureMatrix =
        new Dictionary<string, ExpectedOperationContract>(StringComparer.OrdinalIgnoreCase)
        {
            ["post /api/test/items"] = new("post", "/api/test/items", true, 201, true),
            ["put /api/test/items/{id}"] = new("put", "/api/test/items/{id}", false, 200, false),
        };

    private const string ValidDocumentJson = """
        {
          "paths": {
            "/api/test/items": {
              "parameters": [
                { "name": "filter", "in": "query", "schema": { "type": "string" } }
              ],
              "summary": "Items collection path metadata",
              "description": "Path level description",
              "post": {
                "operationId": "Items_Create",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    }
                  }
                },
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/json": {
                        "schema": { "type": "string" }
                      }
                    }
                  },
                  "400": {
                    "description": "Bad Request",
                    "content": {
                      "application/problem+json": {
                        "schema": { "$ref": "#/components/schemas/ProblemDetails" }
                      }
                    }
                  }
                }
              }
            },
            "/api/test/items/{id}": {
              "put": {
                "operationId": "Items_Update",
                "responses": {
                  "200": {
                    "description": "Success empty body"
                  },
                  "401": {
                    "description": "Unauthorized",
                    "content": {
                      "application/problem+json": {
                        "schema": { "$ref": "#/components/schemas/ProblemDetails" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingErrorResponseContentJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "operationId": "Items_Create",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    }
                  }
                },
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/json": {
                        "schema": { "type": "string" }
                      }
                    }
                  },
                  "400": {
                    "description": "Bad Request without content"
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingRequestBodyJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "operationId": "Items_Create",
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/json": {
                        "schema": { "type": "string" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingSuccessBodyJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "operationId": "Items_Create",
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    }
                  }
                },
                "responses": {
                  "201": {
                    "description": "Created without content"
                  }
                }
              }
            }
          }
        }
        """;

    private const string UnexpectedBodyOnEmpty200Json = """
        {
          "paths": {
            "/api/test/items/{id}": {
              "put": {
                "operationId": "Items_Update",
                "responses": {
                  "200": {
                    "description": "Success with unexpected body",
                    "content": {
                      "application/json": {
                        "schema": { "type": "object" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string WrongErrorMediaTypeJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "400": {
                    "description": "Bad Request",
                    "content": {
                      "application/json": {
                        "schema": { "$ref": "#/components/schemas/ProblemDetails" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MultipleErrorMediaTypesJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "400": {
                    "description": "Bad Request",
                    "content": {
                      "application/problem+json": {
                        "schema": { "$ref": "#/components/schemas/ProblemDetails" }
                      },
                      "application/json": {
                        "schema": { "$ref": "#/components/schemas/ProblemDetails" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingErrorSchemaJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "400": {
                    "description": "Bad Request",
                    "content": {
                      "application/problem+json": {
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string WrongErrorSchemaRefJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "400": {
                    "description": "Bad Request",
                    "content": {
                      "application/problem+json": {
                        "schema": { "$ref": "#/components/schemas/Error" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string WrongRequestBodyMediaTypeJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "requestBody": {
                  "required": true,
                  "content": {
                    "text/plain": {
                      "schema": { "type": "string" }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingRequestBodySchemaJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string WrongSuccessMediaTypeJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/xml": {
                        "schema": { "type": "string" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingSuccessSchemaJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/json": {
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string MissingExpectedSuccessStatusCodeJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "200": {
                    "description": "Returns 200 instead of 201"
                  }
                }
              }
            }
          }
        }
        """;

    private const string Unexpected204StatusCodeJson = """
        {
          "paths": {
            "/api/test/items/{id}": {
              "put": {
                "responses": {
                  "204": {
                    "description": "Forbidden 204 No Content"
                  }
                }
              }
            }
          }
        }
        """;

    private const string UnmappedOperationJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "201": { "description": "Created" }
                }
              }
            },
            "/api/test/items/{id}": {
              "put": {
                "responses": {
                  "200": { "description": "OK" }
                }
              },
              "delete": {
                "responses": {
                  "200": { "description": "OK" }
                }
              }
            }
          }
        }
        """;

    private const string MissingOperationFromDocumentJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "201": { "description": "Created" }
                }
              }
            }
          }
        }
        """;

    private const string RequestBodyNotRequiredJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "requestBody": {
                  "required": false,
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    }
                  }
                },
                "responses": {
                  "201": {
                    "description": "Created"
                  }
                }
              }
            }
          }
        }
        """;

    private const string RequestBodyMultipleMediaTypesJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    },
                    "text/plain": {
                      "schema": { "type": "string" }
                    }
                  }
                },
                "responses": {
                  "201": {
                    "description": "Created"
                  }
                }
              }
            }
          }
        }
        """;

    private const string SuccessResponseMultipleMediaTypesJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/json": {
                        "schema": { "type": "string" }
                      },
                      "application/xml": {
                        "schema": { "type": "string" }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string ForbiddenRequestBodyDeclaredJson = """
        {
          "paths": {
            "/api/test/items/{id}": {
              "put": {
                "requestBody": {
                  "required": true,
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    }
                  }
                },
                "responses": {
                  "200": {
                    "description": "Success empty body"
                  }
                }
              }
            }
          }
        }
        """;

    private const string RequestBodyLacksContentObjectJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "requestBody": {
                  "required": true
                },
                "responses": {
                  "201": {
                    "description": "Created"
                  }
                }
              }
            }
          }
        }
        """;

    private const string ErrorResponseSchemaLacksRefJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "400": {
                    "description": "Bad Request",
                    "content": {
                      "application/problem+json": {
                        "schema": {
                          "type": "object"
                        }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

    private const string OperationLacksResponsesObjectJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "operationId": "Items_Create"
              }
            }
          }
        }
        """;

    private const string Error5xxResponseLacksContentJson = """
        {
          "paths": {
            "/api/test/items": {
              "post": {
                "responses": {
                  "503": {
                    "description": "Service Unavailable without content"
                  }
                }
              }
            }
          }
        }
        """;

    [Test]
    public void Validator_WhenValidDocument_ShouldReportZeroViolations()
    {
        using var doc = JsonDocument.Parse(ValidDocumentJson);
        var operations = OpenApiContractValidator.GetOperationViolations(doc.RootElement, FixtureMatrix);
        var statusCodes = OpenApiContractValidator.GetSuccessStatusCodeViolations(doc.RootElement, FixtureMatrix);
        var errors = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);
        var requestBodies = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);
        var successResponses = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement, FixtureMatrix);

        Assert.Multiple(() =>
        {
            Assert.That(operations, Is.Empty, "Valid document should have 0 operation violations");
            Assert.That(statusCodes, Is.Empty, "Valid document should have 0 status code violations");
            Assert.That(errors, Is.Empty, "Valid document should have 0 error response violations");
            Assert.That(requestBodies, Is.Empty, "Valid document should have 0 requestBody violations");
            Assert.That(successResponses, Is.Empty, "Valid document should have 0 success response violations");
        });
    }

    // --- Group (a): False-Green Gaps from Legacy Code (RED under detector v0) ---

    [Test]
    public void Validator_WhenErrorResponseLacksContent_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingErrorResponseContentJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 400: must declare content object."));
    }

    [Test]
    public void Validator_WhenRequestBodyIsMissing_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingRequestBodyJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post: requestBody is required by contract matrix but missing."));
    }

    [Test]
    public void Validator_WhenSuccessResponseLacksContent_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingSuccessBodyJson);
        var violations = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 201: must declare content object."));
    }

    [Test]
    public void Validator_WhenEmptySuccessResponseHasContent_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(UnexpectedBodyOnEmpty200Json);
        var violations = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items/{id} put response 200: must not declare content (expected empty body per contract)."));
    }

    // --- Group (b): Preserved Existing Checks (Must be GREEN under detector v0) ---

    [Test]
    public void Validator_WhenErrorResponseHasWrongMediaType_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(WrongErrorMediaTypeJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 400 media type must be application/problem+json"));
    }

    [Test]
    public void Validator_WhenErrorResponseHasMultipleMediaTypes_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MultipleErrorMediaTypesJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 400 must have exactly 1 media type"));
    }

    [Test]
    public void Validator_WhenErrorResponseLacksSchema_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingErrorSchemaJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 400 must declare schema"));
    }

    [Test]
    public void Validator_WhenErrorResponseHasWrongSchemaRef_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(WrongErrorSchemaRefJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 400 schema $ref must be #/components/schemas/ProblemDetails"));
    }

    [Test]
    public void Validator_WhenRequestBodyHasWrongMediaType_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(WrongRequestBodyMediaTypeJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post requestBody media type must be application/json"));
    }

    [Test]
    public void Validator_WhenRequestBodyLacksSchema_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingRequestBodySchemaJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post requestBody must declare schema"));
    }

    [Test]
    public void Validator_WhenSuccessResponseHasWrongMediaType_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(WrongSuccessMediaTypeJson);
        var violations = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 201 media type must be application/json"));
    }

    [Test]
    public void Validator_WhenSuccessResponseLacksSchema_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingSuccessSchemaJson);
        var violations = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 201 must declare schema"));
    }

    // --- Group (c): New Capabilities (RED under detector v0 due to stubs/omissions) ---

    [Test]
    public void Validator_WhenSuccessStatusCodeDoesNotMatchMatrix_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingExpectedSuccessStatusCodeJson);
        var violations = OpenApiContractValidator.GetSuccessStatusCodeViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(2));
        Assert.That(violations[0], Is.EqualTo("post /api/test/items: missing expected success response HTTP 201."));
        Assert.That(violations[1], Is.EqualTo("post /api/test/items: unexpected 2xx response HTTP 200 (only HTTP 201 is allowed)."));
    }

    [Test]
    public void Validator_WhenUnexpected204IsDeclared_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(Unexpected204StatusCodeJson);
        var violations = OpenApiContractValidator.GetSuccessStatusCodeViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(2));
        Assert.That(violations[0], Is.EqualTo("put /api/test/items/{id}: missing expected success response HTTP 200."));
        Assert.That(violations[1], Is.EqualTo("put /api/test/items/{id}: unexpected 2xx response HTTP 204 (only HTTP 200 is allowed)."));
    }

    [Test]
    public void Validator_WhenOperationNotMappedInMatrix_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(UnmappedOperationJson);
        var violations = OpenApiContractValidator.GetOperationViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("delete /api/test/items/{id}: exists in OpenAPI document but is missing from contract matrix."));
    }

    [Test]
    public void Validator_WhenMatrixOperationMissingFromDocument_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(MissingOperationFromDocumentJson);
        var violations = OpenApiContractValidator.GetOperationViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("put /api/test/items/{id}: defined in contract matrix but missing from OpenAPI document."));
    }

    [Test]
    public void Validator_WhenRequestBodyLacksRequiredTrue_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(RequestBodyNotRequiredJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post: requestBody must have 'required: true'."));
    }

    // --- Group (d): Extended Branch Protection (Round 3) ---

    [Test]
    public void Validator_WhenRequestBodyHasMultipleMediaTypes_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(RequestBodyMultipleMediaTypesJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post requestBody must declare exactly 1 media type"));
    }

    [Test]
    public void Validator_WhenSuccessResponseHasMultipleMediaTypes_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(SuccessResponseMultipleMediaTypesJson);
        var violations = OpenApiContractValidator.GetSuccessResponseViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 201 must declare exactly 1 media type"));
    }

    [Test]
    public void Validator_WhenForbiddenRequestBodyIsDeclared_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(ForbiddenRequestBodyDeclaredJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items/{id} put: requestBody must not be declared (contract specifies no request body)."));
    }

    [Test]
    public void Validator_WhenRequestBodyLacksContent_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(RequestBodyLacksContentObjectJson);
        var violations = OpenApiContractValidator.GetRequestBodyViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post requestBody: must declare content object."));
    }

    [Test]
    public void Validator_WhenErrorResponseSchemaLacksRef_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(ErrorResponseSchemaLacksRefJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 400 schema must declare $ref"));
    }

    [Test]
    public void Validator_WhenOperationLacksResponsesObject_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(OperationLacksResponsesObjectJson);
        var violations = OpenApiContractValidator.GetSuccessStatusCodeViolations(doc.RootElement, FixtureMatrix);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("post /api/test/items: operation must declare 'responses' object."));
    }

    [Test]
    public void Validator_When5xxResponseLacksContent_ShouldReportExactViolation()
    {
        using var doc = JsonDocument.Parse(Error5xxResponseLacksContentJson);
        var violations = OpenApiContractValidator.GetErrorResponseViolations(doc.RootElement);

        Assert.That(violations, Has.Count.EqualTo(1));
        Assert.That(violations[0], Is.EqualTo("/api/test/items post response 503: must declare content object."));
    }
}
