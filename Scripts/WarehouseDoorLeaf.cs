using Godot;

public partial class WarehouseDoorLeaf : AnimatableBody3D, IDamageable
{
    [Export] public bool IsLeftDoor = true;
    [Export] public NodePath ParentDoorsPath;

    private WarehouseDoors _parentDoors;

    public override void _Ready()
    {
        SyncToPhysics = false;

        if (ParentDoorsPath != null && !ParentDoorsPath.IsEmpty)
        {
            _parentDoors = GetNodeOrNull<WarehouseDoors>(ParentDoorsPath);
        }

        if (_parentDoors == null)
        {
            _parentDoors = GetParent()?.GetParent() as WarehouseDoors ?? GetParent() as WarehouseDoors;
        }
    }

    public void TakeDamage(int amount, Node3D source = null)
    {
        _parentDoors?.OnLeafDamaged(IsLeftDoor, amount, source);
    }
}
