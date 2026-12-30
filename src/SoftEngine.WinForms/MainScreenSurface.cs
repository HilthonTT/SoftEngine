using SoftEngine.Core.Diagnostics;
using SoftEngine.Core.Editing;
using SoftEngine.Core.Geometry;
using SoftEngine.Core.Gizmos;
using SoftEngine.Core.Modeling;
using SoftEngine.Core.Modeling.Modifiers;
using SoftEngine.WinForms.Controls;
using System.Numerics;

namespace SoftEngine.WinForms;

/// <summary>The active object's name, material and modifiers in the properties editor.</summary>
public sealed partial class MainScreen
{
    private void InitializeSurface()
    {
        InitializeName();
        InitializeMaterial();
        InitializeModifiers();
    }

    private Mesh? ActiveMesh => panel3D1.Picked?.Mesh as Mesh;

    #region Name

    private void InitializeName()
    {
        txtObjectName.Leave += (s, e) => CommitName();

        txtObjectName.KeyDown += (s, e) =>
        {
            if (e.KeyCode is not (Keys.Enter or Keys.Escape))
            {
                return;
            }

            if (e.KeyCode == Keys.Escape)
            {
                txtObjectName.Modified = false;
            }

            e.SuppressKeyPress = true;
            panel3D1.Focus();
        };
    }

    private void CommitName()
    {
        if (!txtObjectName.Modified || _namedMesh is not { } mesh)
        {
            return;
        }

        txtObjectName.Modified = false;
        Rename(mesh, txtObjectName.Text);
    }

    private void Rename(Mesh mesh, string text)
    {
        var name = text.Trim() is { Length: > 0 } typed ? typed : null;
        var before = mesh.Name;

        if (name == before || (before is null && name == OutlinerName(mesh)))
        {
            return;
        }

        mesh.Name = name;
        PushAndRefresh(new MeshValueEdit<string?>(mesh, value => mesh.Name = value, before, name, "Rename"));
    }

    /// <summary>Whose name is in the box, which is still the last one's while a click elsewhere commits it.</summary>
    private Mesh? _namedMesh;

    private void UpdateName()
    {
        if (txtObjectName.Focused && ReferenceEquals(_namedMesh, ActiveMesh))
        {
            return;
        }

        CommitName();

        _namedMesh = ActiveMesh;

        var name = panel3D1.Picked?.Mesh is { } mesh ? OutlinerName(mesh) : string.Empty;

        if (txtObjectName.Text != name)
        {
            txtObjectName.Text = name;
        }

        txtObjectName.Enabled = _namedMesh is not null;
    }

    #endregion

    #region Material

    private void InitializeMaterial()
    {
        clrBase.Picked += (s, color) => SetBaseColor(color);

        clrEmission.Picked += (s, color) =>
        {
            if (ActiveMesh is { } mesh)
            {
                var material = mesh.Material;
                SetMaterial(mesh, value => material.Emissive = value, material.Emissive, color, "Emission");
            }
        };

        Bind(numMetallic, "Metallic", m => m.Metallic, (m, value) => m.Metallic = value);
        Bind(numRoughness, "Roughness", m => m.Roughness, (m, value) => m.Roughness = value);
        Bind(numEmission, "Emission Strength", m => m.EmissiveStrength, (m, value) => m.EmissiveStrength = value);
        Bind(numTransmission, "Transmission", m => m.Transmission, (m, value) => m.Transmission = value);
        Bind(numRefraction, "IOR", m => m.IndexOfRefraction, (m, value) => m.IndexOfRefraction = value);

        void Bind(NumberField field, string name, Func<Material, float> get, Action<Material, float> set)
        {
            Mesh? target = null;
            var start = 0f;

            _materialFields.Add((field, get));

            field.EditStarted += (s, e) =>
            {
                target = ActiveMesh;
                start = target is null ? 0f : get(target.Material);
            };

            field.ValueChanged += (s, e) =>
            {
                if (target is { } mesh)
                {
                    set(mesh.Material, field.Value);
                    ShowMaterialChange();
                }
            };

            field.EditCommitted += (s, e) =>
            {
                if (target is { } mesh && get(mesh.Material) is var end && end != start)
                {
                    var material = mesh.Material;
                    _history.Push(new MeshValueEdit<float>(mesh, value => set(material, value), start, end, name));
                }

                target = null;
            };

            field.EditCancelled += (s, e) =>
            {
                if (target is { } mesh)
                {
                    set(mesh.Material, start);
                    ShowMaterialChange();
                }

                target = null;
            };
        }
    }

    private readonly List<(NumberField Field, Func<Material, float> Get)> _materialFields = [];

    private void ShowMaterialChange()
    {
        panel3D1.ResetTemporalHistory();
        panel3D1.Invalidate();
    }

    private void SetMaterial<T>(Mesh mesh, Action<T> set, T before, T after, string description)
    {
        set(after);
        PushAndRefresh(new MeshValueEdit<T>(mesh, set, before, after, description));
    }

    /// <summary>
    /// Colours the material, and with it the triangles of every mesh that wears it: the solid
    /// shading modes read those rather than the material.
    /// </summary>
    private void SetBaseColor(ColorRGB color)
    {
        if (ActiveMesh is not { } active || panel3D1.Scene?.World is not { } world)
        {
            return;
        }

        var material = active.Material;
        var before = material.Diffuse;
        material.Diffuse = color;

        var edits = new List<IEditCommand?>
        {
            new MeshValueEdit<ColorRGB>(active, value => material.Diffuse = value, before, color, "Base Color"),
        };

        foreach (var mesh in world.Meshes.OfType<Mesh>().Where(mesh => mesh.IsEditable && ReferenceEquals(mesh.Material, material)))
        {
            var geometry = mesh.Geometry;
            var colors = new ColorRGB[geometry.TriangleColors.Length];
            Array.Fill(colors, color);

            mesh.Geometry = geometry with
            {
                TriangleColors = colors,
                Model = geometry.Model is { } model ? model with { Cage = MeshOperators.Recolor(model.Cage, color) } : null,
            };

            edits.Add(GeometryEdit.Between(mesh, geometry, "Base Color"));
        }

        PushAndRefresh(CompositeEdit.Combine(edits, "Base Color"));
    }

    private void UpdateMaterialPanel()
    {
        var material = ActiveMesh?.Material;

        pnlSurface.Visible = material is not null;

        if (material is null)
        {
            return;
        }

        clrBase.Value = material.Diffuse;
        clrEmission.Value = material.Emissive;

        foreach (var (field, get) in _materialFields)
        {
            if (!field.IsEditing)
            {
                field.Value = get(material);
            }
        }
    }

    #endregion

    #region Modifiers

    private Mesh? _modifiedMesh;
    private string _modifierShape = string.Empty;
    private readonly List<Action<MeshModifier>> _modifierFields = [];
    private ContextMenuStrip? _modifierMenu;

    private void InitializeModifiers()
    {
        _modifierMenu = new ContextMenuStrip(components)
        {
            BackColor = Theme.Background,
            ForeColor = Theme.TextPrimary,
            ShowImageMargin = false,
            Renderer = new EditorMenuRenderer(),
        };

        (string Name, Func<Mesh, MeshModifier> Create)[] kinds =
        [
            ("Subdivision Surface", _ => new SubdivisionModifier(1)),
            ("Mirror", mesh => new MirrorModifier(GizmoAxis.X, mesh.BoundingRadius * 1e-3f)),
            ("Array", mesh => new ArrayModifier(2, new Vector3(Width(mesh), 0f, 0f))),
            ("Solidify", mesh => new SolidifyModifier(mesh.BoundingRadius * 0.05f)),
            ("Bevel", mesh => new BevelModifier(mesh.BoundingRadius * 0.05f)),
        ];

        foreach (var (name, create) in kinds)
        {
            var item = new ToolStripMenuItem(name);
            item.Click += (s, e) =>
            {
                if (ActiveMesh is { } mesh)
                {
                    AddModifier(create(mesh));
                }
            };
            _modifierMenu.Items.Add(item);
        }

        btnAddModifier.Click += (s, e) => _modifierMenu.Show(btnAddModifier, new Point(0, btnAddModifier.Height));

        static float Width(Mesh mesh) =>
            mesh.Vertices.Length == 0 ? 1f : mesh.Vertices.Max(at => at.X) - mesh.Vertices.Min(at => at.X);
    }

    private void AddModifier(MeshModifier modifier) =>
        ChangeModifiers($"Add {modifier.Name}", modifiers => [.. modifiers, modifier]);

    private void ChangeModifiers(string description, Func<IReadOnlyList<MeshModifier>, IReadOnlyList<MeshModifier>> change)
    {
        if (ActiveMesh is not { IsEditable: true } mesh)
        {
            Notify("This object is bound to a skeleton; it takes no modifiers.");
            return;
        }

        panel3D1.CancelTransform();

        var model = ModelOf(mesh);
        PushAndRefresh(GeometryEdit.SetModel(mesh, model with { Modifiers = change(model.Modifiers) }, description));
    }

    private void ApplyModifiers()
    {
        if (ActiveMesh is not { Model: { } model } mesh)
        {
            return;
        }

        panel3D1.CancelTransform();
        PushAndRefresh(GeometryEdit.SetModel(mesh, new MeshModel(model.Evaluate()), "Apply Modifiers"));
    }

    private void UpdateModifierPanel()
    {
        var mesh = ActiveMesh;
        var modifiers = mesh?.Model?.Modifiers ?? [];
        var shape = string.Join('|', modifiers.Select(modifier => modifier.Name));

        lblModifierHint.Visible = mesh is not { IsEditable: true };
        pnlModifiers.Visible = mesh is { IsEditable: true };
        btnApplyModifiers.Enabled = modifiers.Count > 0;

        if (!ReferenceEquals(mesh, _modifiedMesh) || shape != _modifierShape)
        {
            _modifiedMesh = mesh;
            _modifierShape = shape;
            RebuildModifiers(modifiers);
        }

        for (var i = 0; i < modifiers.Count; i++)
        {
            _modifierFields[i](modifiers[i]);
        }
    }

    private void RebuildModifiers(IReadOnlyList<MeshModifier> modifiers)
    {
        _modifierFields.Clear();
        modifiersPage.SuspendLayout();

        foreach (var old in modifiersPage.Controls.OfType<PropertyPanel>().Where(panel => !ReferenceEquals(panel, pnlModifiers)).ToList())
        {
            modifiersPage.Controls.Remove(old);
            old.Dispose();
        }

        for (var i = 0; i < modifiers.Count; i++)
        {
            modifiersPage.Controls.Add(BuildModifier(modifiers[i], i));
        }

        modifiersPage.ResumeLayout();
    }

    private PropertyPanel BuildModifier(MeshModifier modifier, int index)
    {
        var panel = new PropertyPanel(modifier.Name);
        var show = new List<Action<MeshModifier>>();
        var reach = MathF.Max(1e-4f, ActiveMesh?.BoundingRadius ?? 1f);

        var enabled = panel.Add(Check("Show in Viewport", "Work this modifier into the shape, or leave it out for now"));
        enabled.Click += (s, e) => Replace("Toggle Modifier", was => was with { Enabled = enabled.Checked });
        show.Add(was => enabled.Checked = was.Enabled);

        void Replace(string description, Func<MeshModifier, MeshModifier> change) =>
            ChangeModifiers(description, all => [.. all.Select((was, i) => i == index ? change(was) : was)]);

        void Number<T>(string label, float step, string format, float low, float high, Func<T, float> get, Func<T, float, T> set)
            where T : MeshModifier
        {
            var field = new NumberField { Step = step, Format = format, Minimum = low, Maximum = high };
            panel.Add(new PropertyRow(label, field));
            show.Add(was =>
            {
                if (!field.IsEditing)
                {
                    field.Value = get((T)was);
                }
            });

            MeshGeometry? start = null;
            Mesh? target = null;

            field.EditStarted += (s, e) =>
            {
                panel3D1.CancelTransform();
                target = ActiveMesh;
                start = target?.Geometry;
            };

            field.ValueChanged += (s, e) =>
            {
                if (target is not { Model: { } model } mesh || index >= model.Modifiers.Count || model.Modifiers[index] is not T was)
                {
                    return;
                }

                var next = set(was, field.Value);

                if (next != was)
                {
                    mesh.SetModel(model with { Modifiers = [.. model.Modifiers.Select((m, i) => i == index ? next : m)] });
                    ShowMaterialChange();
                }
            };

            field.EditCommitted += (s, e) =>
            {
                if (target is { } mesh && start is { } before)
                {
                    PushAndRefresh(GeometryEdit.Between(mesh, before, $"{modifier.Name} {label}"));
                }

                target = null;
            };

            field.EditCancelled += (s, e) =>
            {
                if (target is { } mesh && start is { } before)
                {
                    mesh.Geometry = before;
                    ShowMaterialChange();
                }

                target = null;
            };
        }

        switch (modifier)
        {
            case SubdivisionModifier:
                Number<SubdivisionModifier>("Levels", 0.05f, "0", 0, SubdivisionModifier.MaxLevels, m => m.Levels, (m, v) => m with { Levels = (int)MathF.Round(v) });
                break;

            case MirrorModifier:
            {
                var axis = Choice();
                axis.Items.AddRange(["X", "Y", "Z"]);
                panel.Add(new PropertyRow("Axis", axis));
                axis.SelectionChangeCommitted += (s, e) => Replace("Mirror Axis", was => (MirrorModifier)was with { Axis = GizmoAxis.X + axis.SelectedIndex });
                show.Add(was =>
                {
                    if (!axis.DroppedDown)
                    {
                        axis.SelectedIndex = ((MirrorModifier)was).Axis - GizmoAxis.X;
                    }
                });
                Number<MirrorModifier>("Merge", reach * 1e-4f, "0.####", 0f, float.PositiveInfinity, m => m.MergeDistance, (m, v) => m with { MergeDistance = v });
                break;
            }

            case ArrayModifier:
                Number<ArrayModifier>("Count", 0.05f, "0", 1, 1000, m => m.Count, (m, v) => m with { Count = (int)MathF.Round(v) });
                Number<ArrayModifier>("Offset X", reach * 0.01f, "0.###", float.NegativeInfinity, float.PositiveInfinity, m => m.Offset.X, (m, v) => m with { Offset = m.Offset with { X = v } });
                Number<ArrayModifier>("Offset Y", reach * 0.01f, "0.###", float.NegativeInfinity, float.PositiveInfinity, m => m.Offset.Y, (m, v) => m with { Offset = m.Offset with { Y = v } });
                Number<ArrayModifier>("Offset Z", reach * 0.01f, "0.###", float.NegativeInfinity, float.PositiveInfinity, m => m.Offset.Z, (m, v) => m with { Offset = m.Offset with { Z = v } });
                break;

            case SolidifyModifier:
                Number<SolidifyModifier>("Thickness", reach * 0.002f, "0.####", float.NegativeInfinity, float.PositiveInfinity, m => m.Thickness, (m, v) => m with { Thickness = v });
                break;

            case BevelModifier:
                Number<BevelModifier>("Width", reach * 0.001f, "0.####", 0f, float.PositiveInfinity, m => m.Width, (m, v) => m with { Width = v });
                Number<BevelModifier>("Angle", 0.5f, "0.#", 0f, 180f, m => m.AngleLimit * 180f / MathF.PI, (m, v) => m with { AngleLimit = v * MathF.PI / 180f });
                break;
        }

        if (index > 0)
        {
            var up = panel.Add(Push("Move Up", Glyph.None, "Run this modifier before the one above it"));
            up.Click += (s, e) => ChangeModifiers("Move Modifier", all =>
            {
                var next = all.ToList();
                (next[index - 1], next[index]) = (next[index], next[index - 1]);
                return next;
            });
        }

        var remove = panel.Add(Push("Remove", Glyph.None, "Take this modifier off"));
        remove.Click += (s, e) => ChangeModifiers($"Remove {modifier.Name}", all => [.. all.Where((_, i) => i != index)]);

        _modifierFields.Add(was =>
        {
            foreach (var action in show)
            {
                action(was);
            }
        });

        return panel;
    }

    #endregion
}
