namespace MochiDock.Core;

/// <summary>
/// Pure rules governing when the expanded dock stays open and when incoming notifications may switch tabs.
/// </summary>
public static class DockInteractionPolicy
{
    public static bool ShouldKeepExpanded(
        bool isConfirmingUpdate,
        bool isMouseOver,
        bool hasMouseCapture,
        bool hasOpenMenu,
        bool isEditingInDock,
        bool isWindowActive,
        bool isEditableTextFocused,
        bool isDraggingInDock = false) =>
        isConfirmingUpdate
        || isMouseOver
        || hasMouseCapture
        || hasOpenMenu
        || isEditingInDock
        || isDraggingInDock
        || (isWindowActive && isEditableTextFocused);

    public static bool ShouldSwitchTabOnNotification(bool isExpanded) => !isExpanded;
}
