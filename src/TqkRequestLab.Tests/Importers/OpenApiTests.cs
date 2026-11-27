using TqkRequestLab.Core.Enums;
using TqkRequestLab.Core.Models;
using TqkRequestLab.Importers;
using TqkRequestLab.Importers.Models;
using TqkRequestLab.Importers.OpenApi;

namespace TqkRequestLab.Tests.Importers;

public class OpenApiTests
{
    private const string V30Yaml = """
        openapi: 3.0.3
        info:
          title: Pet Store
          version: 1.0.0
        servers:
          - url: https://{env}.pets.test/v1/
            description: Production
            variables:
              env:
                default: api
          - url: http://localhost:5000
            description: Local
        security:
          - bearerAuth: []
        paths:
          /pets:
            get:
              tags: [pets]
              summary: List pets
              parameters:
                - name: limit
                  in: query
                  required: true
                  schema: { type: integer, example: 20 }
                - name: cursor
                  in: query
                  schema: { type: string }
            post:
              tags: [pets]
              operationId: createPet
              requestBody:
                content:
                  application/json:
                    schema:
                      $ref: '#/components/schemas/Pet'
          /pets/{petId}:
            parameters:
              - name: petId
                in: path
                required: true
                schema: { type: string, example: "42" }
            get:
              tags: [pets]
              summary: Get pet
              security: []
            delete:
              summary: Delete pet
              parameters:
                - name: X-Reason
                  in: header
                  required: true
                  schema: { type: string, enum: [sold, lost] }
        components:
          securitySchemes:
            bearerAuth:
              type: http
              scheme: bearer
          schemas:
            Pet:
              type: object
              properties:
                id: { type: integer, readOnly: true }
                name: { type: string }
                tags:
                  type: array
                  items: { type: string }
                owner:
                  $ref: '#/components/schemas/Owner'
            Owner:
              type: object
              properties:
                email: { type: string, format: email }
                pets:
                  type: array
                  items:
                    $ref: '#/components/schemas/Pet'
        """;

    private const string V31Json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Login API", "version": "1" },
          "servers": [ { "url": "https://login.test" } ],
          "paths": {
            "/login": {
              "post": {
                "summary": "Login",
                "security": [ { "key": [] } ],
                "requestBody": {
                  "content": {
                    "application/x-www-form-urlencoded": {
                      "schema": { "type": "object", "properties": { "user": { "type": ["string", "null"] }, "remember": { "type": "boolean" } } }
                    }
                  }
                }
              }
            }
          },
          "components": { "securitySchemes": { "key": { "type": "apiKey", "in": "header", "name": "X-Api-Key" } } }
        }
        """;

    private const string Swagger2 = """
        {
          "swagger": "2.0",
          "info": { "title": "Legacy", "version": "1" },
          "host": "legacy.test",
          "basePath": "/api",
          "schemes": ["https"],
          "securityDefinitions": { "basic": { "type": "basic" } },
          "security": [ { "basic": [] } ],
          "paths": {
            "/items/{id}": {
              "put": {
                "summary": "Update item",
                "consumes": ["application/json"],
                "parameters": [
                  { "name": "id", "in": "path", "required": true, "type": "integer" },
                  { "name": "body", "in": "body", "schema": { "type": "object", "properties": { "title": { "type": "string", "example": "Book" } } } }
                ]
              }
            }
          }
        }
        """;

    private readonly OpenApiImporter _importer = new();

    [Fact]
    public void Read_V30Yaml()
    {
        Assert.True(_importer.CanRead(V30Yaml));
        ImportedCollection c = _importer.Read(V30Yaml);

        Assert.Equal("Pet Store", c.Name);
        Assert.Equal("https://api.pets.test/v1", c.Root.Settings.Variables["baseUrl"]);
        Assert.Equal(["Production", "Local"], c.Environments.Select(e => e.Name));
        Assert.Equal("http://localhost:5000", c.Environments[1].Variables["baseUrl"]);
        Assert.Equal(AuthType.Bearer, c.Root.Settings.Auth.Type);
        Assert.Equal("{{token}}", c.Root.Settings.Auth.Token);

        ImportedFolder pets = Assert.Single(c.Root.Folders);
        Assert.Equal("pets", pets.Name);
        Assert.Equal(["List pets", "createPet", "Get pet"], pets.Requests.Select(r => r.Name));

        HttpRequestItem list = pets.Requests[0];
        Assert.Equal("GET", list.Method);
        Assert.Equal("{{baseUrl}}/pets?limit=20", list.Url);
        Assert.Equal(AuthType.Inherit, list.Auth.Type);

        HttpRequestItem create = pets.Requests[1];
        Assert.Equal(BodyType.Json, create.Body.Type);
        Assert.Contains("\"name\": \"string\"", create.Body.Content);
        Assert.Contains("\"email\": \"user@example.com\"", create.Body.Content);
        Assert.DoesNotContain("\"id\"", create.Body.Content);

        HttpRequestItem get = pets.Requests[2];
        Assert.Equal("{{baseUrl}}/pets/{{petId}}", get.Url);
        Assert.Equal("42", get.Variables["petId"]);
        Assert.Equal(AuthType.None, get.Auth.Type);

        HttpRequestItem delete = Assert.Single(c.Root.Requests);
        Assert.Equal("DELETE", delete.Method);
        Assert.Equal("sold", delete.Headers["X-Reason"]);
    }

    [Fact]
    public void Read_V31Json_FormBodyAndApiKey()
    {
        Assert.True(_importer.CanRead(V31Json));
        ImportedCollection c = _importer.Read(V31Json);
        HttpRequestItem login = Assert.Single(c.Root.Requests);
        Assert.Equal("POST", login.Method);
        Assert.Equal(BodyType.FormUrlEncoded, login.Body.Type);
        Assert.Equal("user=string\nremember=true", login.Body.Content);
        Assert.Equal(AuthType.ApiKey, login.Auth.Type);
        Assert.Equal("X-Api-Key", login.Auth.Key);
        Assert.Empty(c.Environments);
    }

    [Fact]
    public void Read_Swagger2()
    {
        Assert.True(_importer.CanRead(Swagger2));
        ImportedCollection c = _importer.Read(Swagger2);
        Assert.Equal("https://legacy.test/api", c.Root.Settings.Variables["baseUrl"]);
        Assert.Equal(AuthType.Basic, c.Root.Settings.Auth.Type);
        HttpRequestItem put = Assert.Single(c.Root.Requests);
        Assert.Equal("{{baseUrl}}/items/{{id}}", put.Url);
        Assert.Equal(BodyType.Json, put.Body.Type);
        Assert.Contains("\"title\": \"Book\"", put.Body.Content);
    }

    [Fact]
    public void Read_Invalid_Throws()
        => Assert.Throws<ImportException>(() => _importer.Read("openapi: [unclosed"));

    [Fact]
    public void Registry_DetectsOpenApi()
    {
        ImportFormatRegistry registry = new();
        Assert.Equal("openapi", registry.Detect(V30Yaml)?.FormatId);
        Assert.Equal("openapi", registry.Detect(V31Json)?.FormatId);
        Assert.Equal("openapi", registry.Detect(Swagger2)?.FormatId);
    }
}
