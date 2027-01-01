using AngleSharp.Dom;

using Bunit;

using KRAFT.Results.Contracts.Platforms;
using KRAFT.Results.Web.Client.Components;
using KRAFT.Results.Web.Client.Features.Platforms;

using Shouldly;

namespace KRAFT.Results.Web.Client.Tests.Features.Platforms;

public sealed class RackPositionChoiceTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly List<SquatRackPosition> _chosen = [];

    public RackPositionChoiceTests() => _context.JSInterop.Mode = JSRuntimeMode.Loose;

    public void Dispose() => _context.Dispose();

    [Fact]
    public void ShowsARadiogroupOfTheFourPositionsInOrder_EachWithItsNameAndKey()
    {
        // Arrange

        // Act
        IRenderedComponent<RackPositionChoice> cut = Render(SquatRackPosition.Straight);

        // Assert
        cut.Find("[role=radiogroup]").GetAttribute("aria-label").ShouldBe("Hnébeygja, staða");
        cut.FindAll("[role=radio] span").Select(s => s.TextContent).ShouldBe(["Bein", "Inn", "Vinstri inn", "Hægri inn"]);
        cut.FindAll("[role=radio] kbd").Select(k => k.TextContent).ShouldBe(["1", "2", "3", "4"]);
    }

    [Fact]
    public void DrawsEachButtonsOwnPosition_WithoutTheSideLetters()
    {
        // Arrange

        // Act
        IRenderedComponent<RackPositionChoice> cut = Render(SquatRackPosition.Straight);

        // Assert
        IReadOnlyList<IRenderedComponent<RackPositionPicture>> pictures = cut.FindComponents<RackPositionPicture>();
        pictures.Select(p => p.Instance.Position).ShouldBe([SquatRackPosition.Straight, SquatRackPosition.In, SquatRackPosition.LeftIn, SquatRackPosition.RightIn]);
        pictures.ShouldAllBe(p => !p.Instance.ShowSides);
    }

    [Theory]
    [InlineData(SquatRackPosition.Straight, 0)]
    [InlineData(SquatRackPosition.In, 1)]
    [InlineData(SquatRackPosition.LeftIn, 2)]
    [InlineData(SquatRackPosition.RightIn, 3)]
    public void ChecksTheChosenButton_AndNoOther(SquatRackPosition position, int index)
    {
        // Arrange

        // Act
        IRenderedComponent<RackPositionChoice> cut = Render(position);

        // Assert
        cut.FindAll("[role=radio]").Select(b => b.GetAttribute("aria-checked"))
            .ShouldBe(Enumerable.Range(0, 4).Select(i => i == index ? "true" : "false"));
    }

    [Fact]
    public void HasOneTabStop_OnTheChosenButton()
    {
        // Arrange

        // Act
        IRenderedComponent<RackPositionChoice> cut = Render(SquatRackPosition.LeftIn);

        // Assert
        cut.FindAll("[role=radio]").Select(b => b.GetAttribute("tabindex")).ShouldBe(["-1", "-1", "0", "-1"]);
    }

    [Fact]
    public void GivesTheClickedPositionToTheCallback()
    {
        // Arrange
        IRenderedComponent<RackPositionChoice> cut = Render(SquatRackPosition.Straight);

        // Act
        cut.FindAll("[role=radio]")[3].Click();

        // Assert
        _chosen.ShouldBe([SquatRackPosition.RightIn]);
    }

    [Fact]
    public async Task Removal_Succeeds_WhenTheCallToDisposeIsLost()
    {
        // Arrange
        BunitJSModuleInterop module = _context.JSInterop.SetupModule("./Features/Platforms/RackPositionChoice.razor.js");
        module.Mode = JSRuntimeMode.Loose;
        BunitJSModuleInterop keys = module.SetupModule(invocation => invocation.Identifier == "attach");
        keys.SetupVoid("dispose").SetCanceled();
        IRenderedComponent<RackPositionChoice> cut = Render(SquatRackPosition.Straight);
        await cut.WaitForAssertionAsync(() => module.VerifyInvoke("attach"));

        // Act
        Exception? thrown = await Record.ExceptionAsync(async () => await cut.Instance.DisposeAsync());

        // Assert
        thrown.ShouldBeNull();
    }

    private IRenderedComponent<RackPositionChoice> Render(SquatRackPosition position) =>
        _context.Render<RackPositionChoice>(parameters => parameters
            .Add(c => c.Label, "Hnébeygja, staða")
            .Add(c => c.Position, position)
            .Add(c => c.PositionChanged, _chosen.Add));
}
