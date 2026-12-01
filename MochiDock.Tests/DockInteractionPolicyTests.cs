using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class DockInteractionPolicyTests
{
    [Fact]
    public void ShouldKeepExpanded_FalseWhenIdle()
    {
        Assert.False(DockInteractionPolicy.ShouldKeepExpanded(
            isConfirmingUpdate: false,
            isMouseOver: false,
            hasMouseCapture: false,
            hasOpenMenu: false,
            isEditingInDock: false,
            isWindowActive: false,
            isEditableTextFocused: false));
    }

    [Fact]
    public void ShouldKeepExpanded_TrueWhileEditingInDockEvenWhenWindowInactiveAndMouseOutside()
    {
        Assert.True(DockInteractionPolicy.ShouldKeepExpanded(
            isConfirmingUpdate: false,
            isMouseOver: false,
            hasMouseCapture: false,
            hasOpenMenu: false,
            isEditingInDock: true,
            isWindowActive: false,
            isEditableTextFocused: false));
    }

    [Fact]
    public void ShouldKeepExpanded_EditableTextFocusRequiresActiveWindow()
    {
        Assert.False(DockInteractionPolicy.ShouldKeepExpanded(
            isConfirmingUpdate: false,
            isMouseOver: false,
            hasMouseCapture: false,
            hasOpenMenu: false,
            isEditingInDock: false,
            isWindowActive: false,
            isEditableTextFocused: true));

        Assert.True(DockInteractionPolicy.ShouldKeepExpanded(
            isConfirmingUpdate: false,
            isMouseOver: false,
            hasMouseCapture: false,
            hasOpenMenu: false,
            isEditingInDock: false,
            isWindowActive: true,
            isEditableTextFocused: true));
    }

    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    public void ShouldKeepExpanded_HonorsExistingInteractionFlags(
        bool confirmingUpdate, bool mouseOver, bool mouseCapture, bool openMenu)
    {
        Assert.True(DockInteractionPolicy.ShouldKeepExpanded(
            confirmingUpdate, mouseOver, mouseCapture, openMenu,
            isEditingInDock: false, isWindowActive: false, isEditableTextFocused: false));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShouldSwitchTabOnNotification_OnlyWhenCollapsed(bool isExpanded, bool expected)
    {
        Assert.Equal(expected, DockInteractionPolicy.ShouldSwitchTabOnNotification(isExpanded));
    }
}
