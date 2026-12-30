using Godot;
using System;

namespace Bakneko.Waterways;

[Tool]
public partial class RiverControl : HBoxContainer
{
    private bool _isMouseDown;

    [Signal] public delegate void MenuActionEventHandler(RiverMenuActionType action);

    [Export] private OptionButton ConstraintButton { get; set; }
    [Export] private MenuButton RiverMenuButton { get; set; }
    [Export] private CheckBox LocalModeButton { get; set; }
    [Export] private BaseButton SelectButton { get; set; }
    [Export] private BaseButton RemoveButton { get; set; }
    [Export] private BaseButton AddButton { get; set; }

    public ConstraintType CurrentConstraint { get; private set; } = ConstraintType.None;
    public RiverEditMode CurrentEditMode { get; private set; } = RiverEditMode.Select;
    public bool IsLocalEditing { get; private set; } = false;

    #region Signal Handlers

    private void OnSelectModeChange(BaseButton button, RiverEditMode mode, bool useConstraints)
    {
        SelectButton.ButtonPressed = false;
        RemoveButton.ButtonPressed = false;
        AddButton.ButtonPressed = false;

        ConstraintButton.Disabled = !useConstraints;
        LocalModeButton.Disabled = !useConstraints;

        button.ButtonPressed = true;
        CurrentEditMode = mode;
    }

    private void OnConstraintSelected(long index)
    {
        CurrentConstraint = (ConstraintType) (index + 1);
    }

    private void OnLocalModeToggled(bool toggled)
    {
        IsLocalEditing = toggled;
    }

    private void OnMenuButtonPressed(long id)
    {
        if (Enum.IsDefined((RiverMenuActionType)id))
        {
            EmitSignal(SignalName.MenuAction, id);
        }
    }

    #endregion

    public override void _Ready()
    {
        ApplyLocalizedText();

        ConstraintButton.ItemSelected += OnConstraintSelected;
        LocalModeButton.Toggled += OnLocalModeToggled;
        RiverMenuButton.GetPopup().IdPressed += OnMenuButtonPressed;

        SelectButton.Pressed += () => OnSelectModeChange(SelectButton, RiverEditMode.Select, true);
        RemoveButton.Pressed += () => OnSelectModeChange(RemoveButton, RiverEditMode.Remove, false);
        AddButton.Pressed += () => OnSelectModeChange(AddButton, RiverEditMode.Add, true);
    }

    private void ApplyLocalizedText()
    {
        RiverMenuButton.Text = WaterwaysText.T("河流", "River");
        RiverMenuButton.TooltipText = WaterwaysText.T("河道操作", "River actions");

        var menu = RiverMenuButton.GetPopup();
        menu.SetItemText(menu.GetItemIndex((int) RiverMenuActionType.GenerateMeshSibling),
            WaterwaysText.T("生成 MeshInstance3D 兄弟节点", "Generate MeshInstance3D Sibling"));
        menu.SetItemText(menu.GetItemIndex((int) RiverMenuActionType.RecenterRiver),
            WaterwaysText.T("重新居中河道（清空撤销历史）", "Re-center River (Clears Undo)"));
        menu.SetItemText(menu.GetItemIndex((int) RiverMenuActionType.FitToTerrain3D),
            WaterwaysText.T("贴合曲线到 Terrain3D", "Fit Curve to Terrain3D"));

        ConstraintButton.SetItemText((int) ConstraintType.None - 1,
            WaterwaysText.T("无约束", "No Constraints"));
        ConstraintButton.SetItemText((int) ConstraintType.Colliders - 1,
            WaterwaysText.T("吸附到碰撞体", "Snap to Colliders"));
        ConstraintButton.SetItemText((int) ConstraintType.AxisX - 1,
            WaterwaysText.T("X 轴", "Axis X"));
        ConstraintButton.SetItemText((int) ConstraintType.AxisY - 1,
            WaterwaysText.T("Y 轴", "Axis Y"));
        ConstraintButton.SetItemText((int) ConstraintType.AxisZ - 1,
            WaterwaysText.T("Z 轴", "Axis Z"));
        ConstraintButton.SetItemText((int) ConstraintType.PlaneYz - 1,
            WaterwaysText.T("YZ 平面", "Plane YZ"));
        ConstraintButton.SetItemText((int) ConstraintType.PlaneXz - 1,
            WaterwaysText.T("XZ 平面", "Plane XZ"));
        ConstraintButton.SetItemText((int) ConstraintType.PlaneXy - 1,
            WaterwaysText.T("XY 平面", "Plane XY"));
        ConstraintButton.TooltipText = WaterwaysText.T("曲线点约束", "Point constraint");

        LocalModeButton.Text = WaterwaysText.T("局部模式", "Local Mode");
        LocalModeButton.TooltipText = WaterwaysText.T(
            "按 T 切换：约束沿河道节点局部坐标轴生效",
            "Toggle with T: constraints use the river node's local axes");

        SelectButton.TooltipText = WaterwaysText.T("选择/拖动控制点", "Select and drag points");
        AddButton.TooltipText = WaterwaysText.T("添加控制点", "Add points");
        RemoveButton.TooltipText = WaterwaysText.T("移除控制点", "Remove points");
    }

    public bool SpatialGuiInput(InputEvent @event)
    {
        // Avoid changes while navigating the scene with WASD holding the right mouse button
        if (@event is InputEventMouseButton)
        {
            _isMouseDown = @event.IsPressed();
            return false;
        }

        if (@event is not InputEventKey eventKey || !eventKey.IsPressed() || ConstraintButton.Disabled)
        {
            return false;
        }

        // Early exit if any of the modifiers (except shift) is pressed to not override default shortcuts like Ctrl + Z
        if (eventKey.AltPressed || eventKey.CtrlPressed || eventKey.MetaPressed || _isMouseDown)
        {
            return false;
        }

        // Handle local mode switch
        if (eventKey.Keycode == Key.T)
        {
            LocalModeButton.ButtonPressed = !LocalModeButton.ButtonPressed;
            GetViewport().SetInputAsHandled();
            return true;
        }

        var requestedIndex = eventKey.Keycode switch
        {
            Key.S => (int)ConstraintType.Colliders,
            Key.X when !eventKey.ShiftPressed => (int)ConstraintType.AxisX,
            Key.Y when !eventKey.ShiftPressed => (int)ConstraintType.AxisY,
            Key.Z when !eventKey.ShiftPressed => (int)ConstraintType.AxisZ,
            Key.X when eventKey.ShiftPressed => (int)ConstraintType.PlaneYz,
            Key.Y when eventKey.ShiftPressed => (int)ConstraintType.PlaneXz,
            Key.Z when eventKey.ShiftPressed => (int)ConstraintType.PlaneXy,
            _ => 0,
        };

        requestedIndex -= 1;
        if (requestedIndex == -1)
        {
            return false;
        }

        // If the user requested the current selection, we just disable it
        if (requestedIndex == ConstraintButton.Selected)
        {
            requestedIndex = (int) ConstraintType.None - 1;
        }

        ConstraintButton.Select(requestedIndex);
        OnConstraintSelected(requestedIndex);

        GetViewport().SetInputAsHandled();
        return true;
    }
}
