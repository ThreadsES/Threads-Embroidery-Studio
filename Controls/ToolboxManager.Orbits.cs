using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using System.Collections.Generic;
using ThreadsES.Icons;

namespace ThreadsES.Controls
{
    public partial class ToolboxManager
    {
        // Orbit helper nested in ToolboxManager (as a partial extension)
        private class OrbitGroup
        {
            public Border MaxIcon { get; }
            public List<Border> Nodes { get; } = new List<Border>();
            public double AngleOffset { get; set; } = 0.0;

            private readonly ToolboxManager owner;

            public OrbitGroup(ToolboxManager owner, Border maxIcon)
            {
                this.owner = owner;
                MaxIcon = maxIcon;
            }

            public void CreateNodes(IList<int> toolIndices, System.Func<int, IconEntry?> catalogLookup, bool byNumber)
            {
                RemoveAll();
                if (toolIndices == null) return;
                for (int i = 0; i < toolIndices.Count; i++)
                {
                    int key = toolIndices[i];
                    IconEntry? entry = byNumber ? catalogLookup(key) : catalogLookup(key);
                    Border orbitNode;
                    double size = owner.GetOrbitIconSize();
                    if (entry != null)
                    {
                        var src = owner.ResolveImageSource(entry.GetRegularPath());
                        var img = new Image { Source = src, Aspect = Aspect.AspectFill, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill };
                        orbitNode = new Border
                        {
                            WidthRequest = size,
                            HeightRequest = size,
                            Background = Colors.Transparent,
                            StrokeThickness = 0,
                            StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(),
                            Content = img,
                            Opacity = 0
                        };
                        owner.iconCatalogMap[orbitNode] = entry;
                        owner.iconStateMap[orbitNode] = IconState.Regular;
                        owner.SetIconState(orbitNode, IconState.Regular);
                    }
                    else
                    {
                        var variant = owner.GetVariantColor(key);
                        orbitNode = new Border
                        {
                            WidthRequest = size,
                            HeightRequest = size,
                            Background = new SolidColorBrush(variant),
                            Stroke = variant,
                            StrokeThickness = 1,
                            StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(),
                            Content = new Label
                            {
                                Text = ((char)('A' + i)).ToString(),
                                FontSize = 14,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Colors.Black,
                                HorizontalTextAlignment = TextAlignment.Center,
                                VerticalTextAlignment = TextAlignment.Center
                            },
                            Opacity = 0
                        };
                    }
                    orbitNode.ClassId = key.ToString();
                    Nodes.Add(orbitNode);
                    owner.SafeAdd(orbitNode);
                    // Attach hover handlers using owner's helper (platform-aware)
                    try { owner.AttachHoverHandlers(orbitNode); } catch { }

                    // wire gestures similar to legacy behavior
                    var rotate = new PanGestureRecognizer(); double startAngleOffset = 0; double startPointerAngle = 0; double nodeStartX = 0; double nodeStartY = 0;
                    rotate.PanUpdated += (_, e) =>
                    {
                        if (!owner.orbitVisible.Contains(MaxIcon)) return;
                        try
                        {
                            switch (e.StatusType)
                            {
                                case GestureStatus.Started:
                                    startAngleOffset = owner.orbitAngleOffset.TryGetValue(MaxIcon, out var a) ? a : 0;
                                    var maxB = AbsoluteLayout.GetLayoutBounds(MaxIcon);
                                    double cX = maxB.X + maxB.Width / 2.0; double cY = maxB.Y + maxB.Height / 2.0;
                                    var nodeB = AbsoluteLayout.GetLayoutBounds(orbitNode); nodeStartX = nodeB.X + nodeB.Width / 2.0; nodeStartY = nodeB.Y + nodeB.Height / 2.0;
                                    double vx0 = nodeStartX - cX; double vy0 = nodeStartY - cY; startPointerAngle = System.Math.Atan2(vy0, vx0);
                                    if (owner.iconCatalogMap.TryGetValue(orbitNode, out var orbitEntry))
                                    {
                                        System.Diagnostics.Debug.WriteLine($"[RotateStart] orbitClass={orbitNode.ClassId} entry={orbitEntry.IconNumber}");
                                        owner.SetIconState(orbitNode, IconState.DisabledR);
                                    }
                                    else
                                    {
                                        System.Diagnostics.Debug.WriteLine($"[RotateStart] orbitClass={orbitNode.ClassId} has NO catalog entry");
                                    }
                                    break;
                                case GestureStatus.Running:
                                    maxB = AbsoluteLayout.GetLayoutBounds(MaxIcon); cX = maxB.X + maxB.Width / 2.0; cY = maxB.Y + maxB.Height / 2.0;
                                    double currentX = nodeStartX + e.TotalX; double currentY = nodeStartY + e.TotalY;
                                    double vx = currentX - cX; double vy = currentY - cY;
                                    double currentAngle = System.Math.Atan2(vy, vx); double delta = currentAngle - startPointerAngle;
                                    owner.orbitAngleOffset[MaxIcon] = startAngleOffset + delta; if (!owner._isRebuildingOrbit) owner.UpdateOrbitIconsFor(MaxIcon);
                                    break;
                                case GestureStatus.Completed:
                                case GestureStatus.Canceled:
                                    if (owner.iconCatalogMap.TryGetValue(orbitNode, out var orbitEntry2))
                                    {
                                        System.Diagnostics.Debug.WriteLine($"[RotateEnd] orbitClass={orbitNode.ClassId} entry={orbitEntry2.IconNumber}");
                                        owner.SetIconState(orbitNode, owner.subtoolVisible.Contains(orbitNode) ? IconState.Active : IconState.Regular);
                                    }
                                    else
                                    {
                                        System.Diagnostics.Debug.WriteLine($"[RotateEnd] orbitClass={orbitNode.ClassId} NO catalog entry");
                                    }
                                    break;
                            }
                        }
                        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"[RotatePan] {ex.Message}"); }
                    };
                    orbitNode.GestureRecognizers.Add(rotate);

                    var subtoolDoubleTap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
                    subtoolDoubleTap.Tapped += (_, _) => owner.ToggleSubtool(orbitNode, key);
                    orbitNode.GestureRecognizers.Add(subtoolDoubleTap);
                }
            }

            public void RemoveAll()
            {
                foreach (var n in Nodes)
                {
                    try { owner.SafeRemove(n); } catch { }
                    owner.iconCatalogMap.Remove(n); owner.iconStateMap.Remove(n);
                }
                Nodes.Clear();
            }

            public void Show()
            {
                foreach (var n in Nodes) n.Opacity = 1;
            }

            public void Hide()
            {
                foreach (var n in Nodes) n.Opacity = 0;
            }

            public void SetSize(double size)
            {
                foreach (var n in Nodes) { n.WidthRequest = size; n.HeightRequest = size; }
            }

            public void UpdatePositions(double orbitRadius)
            {
                if (Nodes.Count == 0) return;
                var maxB = AbsoluteLayout.GetLayoutBounds(MaxIcon);
                double centerX = maxB.X + maxB.Width / 2.0;
                double centerY = maxB.Y + maxB.Height / 2.0;
                for (int i = 0; i < Nodes.Count; i++)
                {
                    var node = Nodes[i];
                    double angleRad = (System.Math.PI * 2.0) * i / Nodes.Count + (owner.orbitAngleOffset.TryGetValue(MaxIcon, out var a) ? a : 0);
                    double nodeW = node.WidthRequest > 0 ? node.WidthRequest : owner.orbitIconSize;
                    double nodeH = node.HeightRequest > 0 ? node.HeightRequest : owner.orbitIconSize;
                    double x = centerX + System.Math.Cos(angleRad) * orbitRadius - nodeW / 2.0;
                    double y = centerY + System.Math.Sin(angleRad) * orbitRadius - nodeH / 2.0;
                    AbsoluteLayout.SetLayoutBounds(node, new Rect(x, y, nodeW, nodeH));
                }
            }
        }
    }
}
