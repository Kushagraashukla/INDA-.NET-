using System.Diagnostics;
using Inventory.Application;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Demands;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// RET number allocation in a unit of work that already holds unsaved requests, and across separate operating-system processes
/// sharing one disposable SQLite file. ENGINEERING DRAFT, like the rest of W3 P2.
/// </summary>
public sealed class ReturnNumberAllocationTests
{
    private const string WorkerDbVariable = "RET_ALLOC_WORKER_DB";
    private const int Workers = 2;
    private const int PerWorker = 10;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ReturnRequest Request(string number, Guid unit, Guid person, Guid reason, Guid user, DateTime at) => new()
    {
        ReturnNumber = number, UnitId = unit, PersonId = person, ReasonValueId = reason, RequestedByUserId = user, RequestedAt = at,
    };

    private static async Task<(WorkflowWorld World, Guid Reason)> CreateAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        await using var context = w.Host.NewContext();
        var list = new LookupList { ListCode = ReturnRequestService.ReasonListCode, Name = "test list" };
        var value = new LookupValue { LookupListId = list.Id, ValueCode = "TEST_A", Name = "test reason" };
        context.AddRange(list, value);
        await context.SaveChangesAsync(Ct);
        return (w, value.Id);
    }

    // ---------- unsaved requests in the same unit of work ----------

    [Fact]
    public async Task Unsaved_requests_in_the_same_unit_of_work_are_counted_and_never_reused()
    {
        var (w, reason) = await CreateAsync();
        using var _ = w;
        var unit = w.Core.AlphaCompany.Id;
        var person = w.Core.Rifleman.Id;

        // one saved request, then pending ones in the same context that are not saved yet
        await using (var context = w.Host.NewContext())
        {
            context.Add(Request("RET-2026-0001", unit, person, reason, w.AdminUserId, w.Now));
            await context.SaveChangesAsync(Ct);
        }

        var numbers = await w.Host.RunAsync<IServiceProvider, List<string>>(async sp =>
        {
            var context = sp.GetRequiredService<InventoryDbContext>();
            var allocator = sp.GetRequiredService<IRecordNumbers>();
            var allocated = new List<string>();
            for (var i = 0; i < 3; i++)
            {
                var number = await allocator.NextAsync(RecordSeries.ReturnRequest, 2026, Ct);
                allocated.Add(number);
                context.Add(Request(number, unit, person, reason, w.AdminUserId, w.Now)); // pending, not saved
            }

            // an unsaved request of another year does not move the 2026 sequence, and a pending gap-leaving number counts
            context.Add(Request("RET-2025-0099", unit, person, reason, w.AdminUserId, w.Now));
            context.Add(Request("RET-2026-0008", unit, person, reason, w.AdminUserId, w.Now));
            allocated.Add(await allocator.NextAsync(RecordSeries.ReturnRequest, 2026, Ct));
            allocated.Add(await allocator.NextAsync(RecordSeries.ReturnRequest, 2025, Ct));
            allocated.Add(await allocator.NextAsync(RecordSeries.ReturnRequest, 2027, Ct));
            return allocated;
        });

        Assert.Equal(["RET-2026-0002", "RET-2026-0003", "RET-2026-0004", "RET-2026-0009", "RET-2025-0100", "RET-2027-0001"], numbers);
    }

    [Fact]
    public async Task Unsaved_requests_that_were_never_saved_leave_no_trace_in_the_next_unit_of_work()
    {
        var (w, _) = await CreateAsync();
        using var _ = w;

        var first = await w.Host.RunAsync<IServiceProvider, string>(async sp =>
        {
            var context = sp.GetRequiredService<InventoryDbContext>();
            context.Add(Request("RET-2026-0005", w.Core.AlphaCompany.Id, w.Core.Rifleman.Id, Guid.NewGuid(), w.AdminUserId, w.Now));
            return await sp.GetRequiredService<IRecordNumbers>().NextAsync(RecordSeries.ReturnRequest, 2026, Ct);
        });
        var second = await w.Host.RunAsync<IRecordNumbers, string>(n => n.NextAsync(RecordSeries.ReturnRequest, 2026, Ct)); // fresh scope, nothing saved

        Assert.Equal("RET-2026-0006", first);
        Assert.Equal("RET-2026-0001", second);
    }

    // ---------- separate processes ----------

    /// <summary>
    /// Runs in two roles. As the test, it starts <see cref="Workers"/> child processes (this same test assembly, started with
    /// <c>dotnet</c>) against one disposable SQLite file. As the child (the environment variable names the file) it allocates and saves
    /// <see cref="PerWorker"/> requests, each in its own write transaction, through the real allocator and unit of work.
    /// The children use the allocator and the unit of work directly, not the access-gated service, because the service
    /// needs a signed-in user and the pending T2-P1 gate; what is under test is the number allocation and the file lock.
    /// </summary>
    [Fact]
    public async Task Separate_processes_sharing_one_database_receive_unique_sequential_numbers()
    {
        var dbPath = Environment.GetEnvironmentVariable(WorkerDbVariable);
        if (dbPath is not null)
        {
            await RunWorkerAsync(dbPath);
            return;
        }

        var (w, reason) = await CreateAsync();
        using var _ = w;
        var go = Path.Combine(Path.GetTempPath(), "ret-go-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dll = typeof(ReturnNumberAllocationTests).Assembly.Location;
            var children = Enumerable.Range(0, Workers).Select(i =>
            {
                var info = new ProcessStartInfo("dotnet")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                foreach (var argument in new[] { dll, "-method", $"{typeof(ReturnNumberAllocationTests).FullName}.{nameof(Separate_processes_sharing_one_database_receive_unique_sequential_numbers)}" })
                {
                    info.ArgumentList.Add(argument);
                }

                info.Environment[WorkerDbVariable] = w.Host.Database.FilePath;
                info.Environment["RET_ALLOC_GO"] = go;
                info.Environment["RET_ALLOC_UNIT"] = w.Core.AlphaCompany.Id.ToString();
                info.Environment["RET_ALLOC_PERSON"] = w.Core.Rifleman.Id.ToString();
                info.Environment["RET_ALLOC_REASON"] = reason.ToString();
                info.Environment["RET_ALLOC_USER"] = w.AdminUserId.ToString();
                info.Environment["RET_ALLOC_TAG"] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Process.Start(info) ?? throw new InvalidOperationException("The worker process did not start.");
            }).ToList();

            var outputs = children.Select(c => c.StandardOutput.ReadToEndAsync(Ct)).ToList();
            var errors = children.Select(c => c.StandardError.ReadToEndAsync(Ct)).ToList();
            await Task.Delay(TimeSpan.FromSeconds(8), Ct); // let both children start and reach the barrier
            await File.WriteAllTextAsync(go, "go", Ct);
            foreach (var child in children)
            {
                await child.WaitForExitAsync(Ct);
            }

            for (var i = 0; i < children.Count; i++)
            {
                Assert.True(children[i].ExitCode == 0, $"worker {i} exited {children[i].ExitCode}:{Environment.NewLine}{await outputs[i]}{await errors[i]}");
                Assert.Contains("Total: 1", await outputs[i], StringComparison.Ordinal);
            }

            await using var context = w.Host.NewContext();
            var saved = await context.ReturnRequests.AsNoTracking().Select(r => r.ReturnNumber).ToListAsync(Ct);
            var expected = Enumerable.Range(1, Workers * PerWorker).Select(n => $"RET-2026-{n:D4}").ToList();
            Assert.Equal(expected, saved.Order(StringComparer.Ordinal).ToList());
        }
        finally
        {
            File.Delete(go);
        }
    }

    private static async Task RunWorkerAsync(string dbPath)
    {
        var go = Environment.GetEnvironmentVariable("RET_ALLOC_GO")!;
        var unit = Guid.Parse(Environment.GetEnvironmentVariable("RET_ALLOC_UNIT")!);
        var person = Guid.Parse(Environment.GetEnvironmentVariable("RET_ALLOC_PERSON")!);
        var reason = Guid.Parse(Environment.GetEnvironmentVariable("RET_ALLOC_REASON")!);
        var user = Guid.Parse(Environment.GetEnvironmentVariable("RET_ALLOC_USER")!);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(Path.GetTempPath());
        services.Configure<DatabaseOptions>(o => o.Path = dbPath);
        services.AddSingleton<ICurrentUser>(new TestCurrentUser { UserId = user });
        services.AddSingleton<IClock>(new TestClock());
        services.AddSingleton<IPasswordHasher>(new Pbkdf2PasswordHasher(2_000));
        await using var provider = services.BuildServiceProvider();

        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!File.Exists(go))
        {
            Assert.True(DateTime.UtcNow < deadline, "The start signal never arrived.");
            await Task.Delay(20, Ct);
        }

        for (var i = 0; i < PerWorker; i++)
        {
            await using var scope = provider.CreateAsyncScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var context = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var allocator = scope.ServiceProvider.GetRequiredService<IRecordNumbers>();
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var number = await allocator.NextAsync(RecordSeries.ReturnRequest, 2026, ct);
                context.Add(Request(number, unit, person, reason, user, new DateTime(2026, 1, 15, 6, 0, 0, DateTimeKind.Utc)));
                await unitOfWork.SaveChangesAsync(ct);
                return number;
            }, Ct);
        }
    }
}
