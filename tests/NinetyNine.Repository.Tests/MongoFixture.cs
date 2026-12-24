using Docker.DotNet.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NinetyNine.Repository;
using Testcontainers.MongoDb;

namespace NinetyNine.Repository.Tests;

/// <summary>
/// xUnit class fixture that starts a real MongoDB container via Testcontainers.
/// Shared across all test classes in the <see cref="MongoCollection"/> collection.
/// Each test class gets a fresh database to avoid cross-test pollution.
/// </summary>
public sealed class MongoFixture : IAsyncLifetime
{
    // Every test gets a fresh database, and each one costs ~50 WiredTiger
    // files (16 collections + their indexes). Docker's default nofile soft
    // limit of 2048 runs out around the 35th database: mongod gets EMFILE,
    // WiredTiger panics, the container exits 14, and every later test times
    // out selecting a server. MongoDB's production recommendation is 64000.
    private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:7")
        .WithCreateParameterModifier(parameters =>
        {
            parameters.HostConfig ??= new HostConfig();
            parameters.HostConfig.Ulimits = [new Ulimit { Name = "nofile", Soft = 64000, Hard = 64000 }];
            // The data is thrown away, so keep it in memory: creating databases waits on the disk
            // for every one, which is most of the run time on a slow disk.
            parameters.HostConfig.Tmpfs = new Dictionary<string, string> { ["/data/db"] = "size=2g" };
        })
        .Build();

    public IMongoClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        BsonConfiguration.Register();
        Client = new MongoClient(_container.GetConnectionString());
    }

    /// <summary>
    /// Returns a fresh database with a unique name so test classes are isolated.
    /// No indexes — use <see cref="CreateDbContext"/> when the test needs them.
    /// </summary>
    public IMongoDatabase GetFreshDatabase()
    {
        var dbName = $"ninetynine_test_{Guid.NewGuid():N}";
        return Client.GetDatabase(dbName);
    }

    /// <summary>
    /// Creates a <see cref="INinetyNineDbContext"/> backed by a fresh database.
    /// </summary>
    public INinetyNineDbContext CreateDbContext()
    {
        var db = GetFreshDatabase();
        var settings = Options.Create(new MongoDbSettings
        {
            ConnectionString = _container.GetConnectionString(),
            DatabaseName = db.DatabaseNamespace.DatabaseName
        });
        var context = new NinetyNineDbContext(Client, settings);

        // The context no longer creates indexes on construction (DEF-020);
        // the Web host does it once at startup. A fresh database needs them
        // for the unique-constraint tests. ConfigureAwait(false) inside
        // EnsureAsync makes the blocking wait safe under xUnit's sync context.
        NinetyNineIndexes.EnsureAsync(context).GetAwaiter().GetResult();
        return context;
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
