using Microsoft.JSInterop;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests;

public sealed class ScriptObjectsTests
{
    private readonly List<string> _calls = [];

    public ScriptObjectsTests()
    {
        Handle = new RecordingReference("handle", _calls);
        Module = new RecordingReference("module", _calls);
    }

    private RecordingReference Handle { get; }

    private RecordingReference Module { get; }

    public static TheoryData<Exception> LostCalls() =>
    [
        new JSDisconnectedException("The connection is gone."),
        new TaskCanceledException(),
    ];

    [Fact]
    public async Task CallsDisposeOnTheHandle_ThenDisposesTheHandle_ThenTheModule()
    {
        // Act
        await ScriptObjects.ReleaseAsync(Handle, Module);

        // Assert
        _calls.ShouldBe(["handle.dispose", "handle.DisposeAsync", "module.DisposeAsync"]);
    }

    [Fact]
    public async Task DisposesTheModule_WhenThereIsNoHandle()
    {
        // Act
        await ScriptObjects.ReleaseAsync(null, Module);

        // Assert
        _calls.ShouldBe(["module.DisposeAsync"]);
    }

    [Fact]
    public async Task ReleasesTheHandle_WhenThereIsNoModule()
    {
        // Act
        await ScriptObjects.ReleaseAsync(Handle, null);

        // Assert
        _calls.ShouldBe(["handle.dispose", "handle.DisposeAsync"]);
    }

    [Theory]
    [MemberData(nameof(LostCalls))]
    public async Task EndsQuietly_WhenACallOnTheHandleIsLost(Exception lost)
    {
        // Arrange
        Handle.Failure = lost;

        // Act
        Exception? thrown = await Record.ExceptionAsync(() => ScriptObjects.ReleaseAsync(Handle, Module));

        // Assert
        thrown.ShouldBeNull();
        _calls.ShouldBe(["handle.dispose"]);
    }

    [Theory]
    [MemberData(nameof(LostCalls))]
    public async Task EndsQuietly_WhenDisposingTheModuleIsLost(Exception lost)
    {
        // Arrange
        Module.Failure = lost;

        // Act
        Exception? thrown = await Record.ExceptionAsync(() => ScriptObjects.ReleaseAsync(Handle, Module));

        // Assert
        thrown.ShouldBeNull();
        _calls.ShouldBe(["handle.dispose", "handle.DisposeAsync", "module.DisposeAsync"]);
    }

    [Fact]
    public async Task ThrowsOn_WhenTheScriptItselfFails()
    {
        // Arrange
        JSException failure = new("The script failed.");
        Handle.Failure = failure;

        // Act
        Exception? thrown = await Record.ExceptionAsync(() => ScriptObjects.ReleaseAsync(Handle, Module));

        // Assert
        thrown.ShouldBeSameAs(failure);
    }

    private sealed class RecordingReference(string name, List<string> calls) : IJSObjectReference
    {
        internal Exception? Failure { get; set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => Record<TValue>(identifier);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            Record<TValue>(identifier);

        public ValueTask DisposeAsync()
        {
            calls.Add($"{name}.{nameof(DisposeAsync)}");
            return Failure is null ? ValueTask.CompletedTask : ValueTask.FromException(Failure);
        }

        private ValueTask<TValue> Record<TValue>(string identifier)
        {
            calls.Add($"{name}.{identifier}");
            return Failure is null ? ValueTask.FromResult<TValue>(default!) : ValueTask.FromException<TValue>(Failure);
        }
    }
}
