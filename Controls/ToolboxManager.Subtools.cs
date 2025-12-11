using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;

namespace ThreadsES.Controls
{
    public partial class ToolboxManager
    {
        // Debug toggle (set false to disable markers quickly)
        private bool _debugSubtoolMarkers = true; // EASY TO REMOVE
        private readonly Dictionary<Border, Label> _debugAnchorX = new();
        private readonly Dictionary<Border, Label> _debugOppositeX = new();

        // Cache sampled boundaries per subtool size to avoid recomputing each frame
        private readonly Dictionary<Border, (double w, double h, List<(double x,double y)> pts)> _boundaryCache = new();

        private void ToggleSubtool(Border orbitNode,int paletteIndex)
        {
            if(subtoolMap.ContainsKey(orbitNode))
            {
                if(subtoolVisible.Contains(orbitNode)) HideSubtool(orbitNode); else ShowSubtool(orbitNode);
            }
            else
            {
                CreateSubtool(orbitNode,paletteIndex); ShowSubtool(orbitNode); RefreshOrbitLayouts();
            }
        }

        private bool IsCatalogOrbitA(Border orbitNode)
        {
            // Catalog orbit nodes for max icon may use an Image as content (not a Label).
            // Treat any orbit node that has an icon catalog entry as the special catalog slot A.
            return iconCatalogMap.ContainsKey(orbitNode);
        }

        private void CreateSubtool(Border orbitNode,int paletteIndex)
        {
            // Delegate to the pill implementations in the other partial so we keep one canonical pill UI.
            bool isCatalogA = IsCatalogOrbitA(orbitNode);
            string? letter = (orbitNode.Content as Label)?.Text;
            if (letter == "A" || isCatalogA)
            {
                // Type 1: slider pill
                CreatePillSubtool(orbitNode, paletteIndex);
            }
            else
            {
                // Type 2: multi-icon pill
                CreateMultiIconSubtool(orbitNode, paletteIndex);
            }
        }

        private void ShowSubtool(Border orbitNode)
        {
            if(!subtoolMap.TryGetValue(orbitNode,out var sub)) return;
            subtoolVisible.Add(orbitNode);
            var max = GetMaxIconForOrbitNode(orbitNode);
            if(max!=null && orbitVisible.Contains(max))
            {
                sub.Opacity = 1;
                // Position the subtool immediately around its orbit node
                try
                {
                    RefreshSubtoolPositions(max);
                }
                catch { }
            }
            if(iconCatalogMap.ContainsKey(orbitNode)) SetIconState(orbitNode, Icons.IconState.Active);
        }

        private Border? GetMaxIconForOrbitNode(Border orbitNode)
        {
            // Check new OrbitGroup containers first
            foreach (var kv in orbitGroups)
            {
                if (kv.Value.Nodes.Contains(orbitNode)) return kv.Key;
            }
            // Fallback to legacy orbitIconMap
            foreach (var kv in orbitIconMap)
            {
                if (kv.Value.Contains(orbitNode))
                {
                    return kv.Key;
                }
            }
            return null;
        }

        private void HideSubtool(Border orbitNode)
        {
            if(!subtoolMap.TryGetValue(orbitNode,out var sub)) return;
            subtoolVisible.Remove(orbitNode);
            sub.Opacity = 0;
            if(iconCatalogMap.ContainsKey(orbitNode)) SetIconState(orbitNode, Icons.IconState.Regular);
            RemoveDebugMarkers(orbitNode);
        }

        private void HideSubtoolTemporarily(Border orbitNode)
        {
            if(!subtoolMap.TryGetValue(orbitNode,out var sub)) return;
            sub.Opacity = 0;
            if(iconCatalogMap.ContainsKey(orbitNode) && !subtoolVisible.Contains(orbitNode)) SetIconState(orbitNode, Icons.IconState.Regular);
            RemoveDebugMarkers(orbitNode);
        }

        private void RefreshSubtoolPositions(Border maxIcon)
        {
            if (!maximizedIcons.Contains(maxIcon)) return;
            List<Border> orbitNodes = null;
            // Prefer OrbitGroup if present
            if (orbitGroups.TryGetValue(maxIcon, out var group))
            {
                orbitNodes = group.Nodes;
            }
            else if (!orbitIconMap.TryGetValue(maxIcon, out orbitNodes))
            {
                return;
            }
            double orbitRadius = OrbitRadius(maxIcon);
            for (int i = 0; i < orbitNodes.Count; i++)
            {
                var node = orbitNodes[i];
                double angleRad = (System.Math.PI * 2.0) * i / orbitNodes.Count + GetOrbitAngle(maxIcon);
                ArrangeSubtoolPosition(maxIcon, node, angleRad, orbitRadius);
            }
        }

        private double OrbitRadius(Border maxIcon)
        {
            return (maxIcon.WidthRequest + orbitIconSize) / 2.0 + orbitExtraDistance;
        }

        // Debug marker helpers (re-added)
        private void RemoveDebugMarkers(Border orbitNode)
        {
            if(_debugAnchorX.TryGetValue(orbitNode,out var a)){ SafeRemove(a); _debugAnchorX.Remove(orbitNode); }
            if(_debugOppositeX.TryGetValue(orbitNode,out var g)){ SafeRemove(g); _debugOppositeX.Remove(orbitNode); }
        }
        private void UpdateDebugMarkers(Border orbitNode,double anchorX,double anchorY,double greenX,double greenY)
        {
            if(!_debugSubtoolMarkers) return;
            if(!_debugAnchorX.TryGetValue(orbitNode,out var anchorLbl))
            {
                anchorLbl=new Label{ Text="X", TextColor=Colors.Red, FontSize=12, FontAttributes=FontAttributes.Bold, InputTransparent=true, HorizontalTextAlignment=TextAlignment.Center, VerticalTextAlignment=TextAlignment.Center };
                _debugAnchorX[orbitNode]=anchorLbl; SafeAdd(anchorLbl);
            }
            if(!_debugOppositeX.TryGetValue(orbitNode,out var greenLbl))
            {
                greenLbl=new Label{ Text="X", TextColor=Colors.Green, FontSize=12, FontAttributes=FontAttributes.Bold, InputTransparent=true, HorizontalTextAlignment=TextAlignment.Center, VerticalTextAlignment=TextAlignment.Center };
                _debugOppositeX[orbitNode]=greenLbl; SafeAdd(greenLbl);
            }
            AbsoluteLayout.SetLayoutBounds(anchorLbl,new Rect(anchorX-6,anchorY-6,12,12));
            AbsoluteLayout.SetLayoutBounds(_debugOppositeX[orbitNode],new Rect(greenX-6,greenY-6,12,12));
        }

        // Precise distance from center to boundary of rounded rectangle (uniform corner radius) or ellipse
        private double PillBoundaryDistance(Border sub,double width,double height,double dx,double dy)
        {
            double mag = System.Math.Sqrt(dx*dx + dy*dy); if(mag < 1e-9) return 0; dx/=mag; dy/=mag; // normalize
            double halfW = width/2.0; double halfH = height/2.0;
            if(sub.StrokeShape is Ellipse)
            {
                double denom = (dx*dx)/(halfW*halfW) + (dy*dy)/(halfH*halfH);
                return denom>0 ? 1.0/System.Math.Sqrt(denom) : 0;
            }
            if(sub.StrokeShape is RoundRectangle rr)
            {
                double r = rr.CornerRadius.TopLeft; if(r<0) r=0; if(r>halfW) r=halfW; if(r>halfH) r=halfH;
                double innerHalfW = halfW - r; double innerHalfH = halfH - r;
                if(innerHalfW <= 0 || innerHalfH <= 0)
                {
                    double denom = (dx*dx)/(halfW*halfW) + (dy*dy)/(halfH*halfH);
                    return denom>0 ? 1.0/System.Math.Sqrt(denom) : 0;
                }
                double adx = System.Math.Abs(dx); double ady = System.Math.Abs(dy);
                // Try hit vertical side of inner rectangle
                double tVert = double.PositiveInfinity; bool vertOk=false;
                if(adx > 1e-9)
                {
                    tVert = innerHalfW / adx; double yAt = tVert * ady; if(yAt <= innerHalfH + 1e-9) vertOk = true;
                }
                // Try horizontal side
                double tHoriz = double.PositiveInfinity; bool horizOk=false;
                if(ady > 1e-9)
                {
                    tHoriz = innerHalfH / ady; double xAt = tHoriz * adx; if(xAt <= innerHalfW + 1e-9) horizOk = true;
                }
                if(vertOk && (!horizOk || tVert <= tHoriz)) return tVert + r; // add corner radius offset
                if(horizOk && (!vertOk || tHoriz <= tVert)) return tHoriz + r;
                // Corner arc intersection solve: circle center at (sign(dx)*innerHalfW, sign(dy)*innerHalfH), radius r
                double Cx = System.Math.Sign(dx) * innerHalfW; double Cy = System.Math.Sign(dy) * innerHalfH;
                // Solve (t*dx - Cx)^2 + (t*dy - Cy)^2 = r^2
                double A = 1.0; // dx^2 + dy^2 = 1
                double B = -2*(dx*Cx + dy*Cy);
                double C = Cx*Cx + Cy*Cy - r*r;
                double disc = B*B - 4*A*C; if(disc < 0) disc = 0;
                double tCorner = (-B + System.Math.Sqrt(disc)) / (2*A);
                return tCorner; // already correct distance
            }
            // Rectangle fallback
            double adx2 = System.Math.Abs(dx); double ady2 = System.Math.Abs(dy);
            double tV = adx2>1e-9? halfW/adx2 : double.PositiveInfinity; double tH = ady2>1e-9? halfH/ady2 : double.PositiveInfinity;
            return System.Math.Min(tV,tH);
        }

        // Sample pill boundary at discrete points for accurate curve tracking (clean version)
        private List<(double x, double y)> SamplePillBoundary(Border sub, double width, double height, int sampleCount = 72)
        {
            var points = new List<(double x,double y)>();
            if(sub.StrokeShape is RoundRectangle rr)
            {
                double r = rr.CornerRadius.TopLeft; if(r < 0) r = 0;
                double halfW = width / 2.0; double halfH = height / 2.0;
                if(r > halfW) r = halfW; if(r > halfH) r = halfH;
                // SPECIAL CASE: true pill (endcaps are perfect semicircles) when r == halfH
                if(System.Math.Abs(r - halfH) < 0.001)
                {
                    // Horizontal pill: rectangle width (width - height) plus two semicircles radius r = halfH.
                    double rectHalfW = halfW - r; // half-width of central rectangle
                    if(rectHalfW < 0) rectHalfW = 0;
                    int arcSamples = System.Math.Max(12, sampleCount/4); // quarter circle resolution
                    // Top edge left->right excluding corners
                    int flatSamples = System.Math.Max(2, (int)System.Math.Ceiling((rectHalfW*2.0)/r * arcSamples/ (System.Math.PI/2.0))); // proportionally sample
                    for(int i=0;i<=flatSamples;i++)
                    {
                        double t = flatSamples==0?0: i/(double)flatSamples; // 0..1
                        double x = -rectHalfW + t*(2*rectHalfW);
                        points.Add((x, -halfH));
                    }
                    // Right endcap (top -> bottom): angles -90 to +90
                    for(int i=0;i<=arcSamples;i++)
                    {
                        double ang = -System.Math.PI/2.0 + i*(System.Math.PI/arcSamples);
                        double x = rectHalfW + r*System.Math.Cos(ang);
                        double y = r*System.Math.Sin(ang);
                        points.Add((x,y));
                    }
                    // Bottom edge right->left
                    for(int i=0;i<=flatSamples;i++)
                    {
                        double t = flatSamples==0?0: i/(double)flatSamples;
                        double x = rectHalfW - t*(2*rectHalfW);
                        points.Add((x, halfH));
                    }
                    // Left endcap (bottom -> top): angles +90 to +270 (or +90 to -90)
                    for(int i=0;i<=arcSamples;i++)
                    {
                        double ang = System.Math.PI/2.0 + i*(System.Math.PI/arcSamples);
                        double x = -rectHalfW + r*System.Math.Cos(ang);
                        double y = r*System.Math.Sin(ang);
                        points.Add((x,y));
                    }
                    // Densify flats slightly for better midpoint selection
                    return DensifyFlats(points);
                }
                // Generic rounded rectangle sampling (not a perfect pill)
                double innerHalfW = halfW - r; double innerHalfH = halfH - r;
                if(innerHalfW <= 0 || innerHalfH <= 0)
                {
                    // Degenerate -> ellipse approximation
                    for(int i=0;i<sampleCount;i++)
                    {
                        double ang = (i/(double)sampleCount) * System.Math.PI * 2.0;
                        points.Add((halfW * System.Math.Cos(ang), halfH * System.Math.Sin(ang)));
                    }
                    return points;
                }
                int cornerSteps = System.Math.Max(12, sampleCount/8);
                // TOP flat
                int topFlatSteps = System.Math.Max(2,(int)System.Math.Ceiling((innerHalfW*2.0)/ (r*System.Math.PI/ cornerSteps)));
                for(int i=0;i<=topFlatSteps;i++) points.Add((-innerHalfW + i*(2*innerHalfW/topFlatSteps), -halfH));
                // Top-right corner (-90 -> 0)
                for(int i=0;i<=cornerSteps;i++)
                {
                    double ang = -System.Math.PI/2.0 + i*(System.Math.PI/2.0/cornerSteps);
                    points.Add((innerHalfW + r*System.Math.Cos(ang), -innerHalfH + r*System.Math.Sin(ang)));
                }
                // RIGHT flat
                int rightFlatSteps = System.Math.Max(2,(int)System.Math.Ceiling((innerHalfH*2.0)/ (r*System.Math.PI/ cornerSteps)));
                for(int i=1;i<=rightFlatSteps;i++) points.Add((halfW, -innerHalfH + i*(2*innerHalfH/rightFlatSteps)));
                // Bottom-right corner (0 -> 90)
                for(int i=0;i<=cornerSteps;i++)
                {
                    double ang = 0 + i*(System.Math.PI/2.0/cornerSteps);
                    points.Add((innerHalfW + r*System.Math.Cos(ang), innerHalfH + r*System.Math.Sin(ang)));
                }
                // BOTTOM flat
                for(int i=0;i<=topFlatSteps;i++) points.Add((innerHalfW - i*(2*innerHalfW/topFlatSteps), halfH));
                // Bottom-left corner (90 -> 180)
                for(int i=0;i<=cornerSteps;i++)
                {
                    double ang = System.Math.PI/2.0 + i*(System.Math.PI/2.0/cornerSteps);
                    points.Add((-innerHalfW + r*System.Math.Cos(ang), innerHalfH + r*System.Math.Sin(ang)));
                }
                // LEFT flat
                for(int i=1;i<=rightFlatSteps;i++) points.Add((-halfW, innerHalfH - i*(2*innerHalfH/rightFlatSteps)));
                // Top-left corner (180 -> 270) excluding final duplicate
                for(int i=1;i<cornerSteps;i++)
                {
                    double ang = System.Math.PI + i*(System.Math.PI/2.0/cornerSteps);
                    points.Add((-innerHalfW + r*System.Math.Cos(ang), -innerHalfH + r*System.Math.Sin(ang)));
                }
                return DensifyFlats(points);
            }
            else if(sub.StrokeShape is Ellipse)
            {
                double halfW = width/2.0; double halfH = height/2.0;
                for(int i=0;i<sampleCount;i++)
                {
                    double ang = (i/(double)sampleCount) * System.Math.PI * 2.0;
                    points.Add((halfW * System.Math.Cos(ang), halfH * System.Math.Sin(ang)));
                }
                return points;
            }
            else // Rectangle
            {
                double halfW = width/2.0; double halfH = height/2.0;
                int flatSamples = System.Math.Max(4, sampleCount/4);
                for(int i=0;i<=flatSamples;i++) points.Add((-halfW + i*(2*halfW/flatSamples), -halfH));
                for(int i=1;i<=flatSamples;i++) points.Add((halfW, -halfH + i*(2*halfH/flatSamples)));
                for(int i=0;i<=flatSamples;i++) points.Add((halfW - i*(2*halfW/flatSamples), halfH));
                for(int i=1;i<=flatSamples;i++) points.Add((-halfW, halfH - i*(2*halfH/flatSamples)));
                return DensifyFlats(points);
            }
        }

        private List<(double x,double y)> DensifyFlats(List<(double x,double y)> src)
        {
            const double maxFlatSpacing = 0.6; // finer sampling on flats for midpoint detection
            var densified = new List<(double x,double y)>();
            for(int i=0;i<src.Count-1;i++)
            {
                var a = src[i]; var b = src[i+1];
                densified.Add(a);
                double dx = b.x - a.x; double dy = b.y - a.y;
                bool flat = System.Math.Abs(dy) < 1e-6 || System.Math.Abs(dx) < 1e-6;
                if(flat)
                {
                    double dist = System.Math.Abs(dx) + System.Math.Abs(dy);
                    int extra = (int)System.Math.Floor(dist / maxFlatSpacing) - 1;
                    if(extra > 0)
                    {
                        double stepX = dx/(extra+1); double stepY = dy/(extra+1);
                        for(int k=1;k<=extra;k++) densified.Add((a.x + stepX*k, a.y + stepY*k));
                    }
                }
            }
            if(src.Count>0) densified.Add(src[^1]);
            return densified;
        }

        // Dense sampling: per ~pixel along entire pill outline (round-rectangle)
        private List<(double x,double y)> DenseSamplePillBoundary(Border sub,double width,double height)
        {
            var pts = new List<(double,double)>();
            if(sub.StrokeShape is not RoundRectangle rr) return pts; // expect round pill
            double r = rr.CornerRadius.TopLeft; if(r<0) r=0;
            double halfW = width/2.0; double halfH = height/2.0;
            if(r>halfW) r=halfW; if(r>halfH) r=halfH;
            // Horizontal pill assumption: full height flat top/bottom, endcaps are semicircles of radius r
            double innerHalfW = halfW - r; // flat region half-width inside endcaps
            double flatWidth = innerHalfW * 2.0;
            if(flatWidth < 0) flatWidth = 0;
            // Resolution ~1 logical unit (pixel) along flats
            int flatSamples = (int)System.Math.Max(2, System.Math.Round(flatWidth));
            // Arc resolution: ensure arc length step <= 1 unit: stepAngle = 1 / r
            double stepAngle = r > 0 ? (1.0 / r) : (System.Math.PI/8); // fallback
            int arcSamplesQuarter = r>0 ? (int)System.Math.Ceiling((System.Math.PI/2.0)/stepAngle) : 1;
            if(arcSamplesQuarter < 4) arcSamplesQuarter = 4;
            // TOP flat edge (y = -halfH) from left inner to right inner
            for(int i=0;i<=flatSamples;i++)
            {
                double t = flatSamples==0?0: i/(double)flatSamples; // 0..1
                double x = -innerHalfW + t * (2*innerHalfW);
                pts.Add((x, -halfH));
            }
            // Right top quarter arc: center (innerHalfW,0), angles -90 to 0 deg
            for(int i=0;i<=arcSamplesQuarter;i++)
            {
                double ang = -System.Math.PI/2.0 + (i/(double)arcSamplesQuarter)*(System.Math.PI/2.0);
                double x = innerHalfW + r*System.Math.Cos(ang);
                double y = r*System.Math.Sin(ang);
                pts.Add((x,y));
            }
            // Right bottom quarter arc: angles 0 to 90 deg
            for(int i=0;i<=arcSamplesQuarter;i++)
            {
                double ang = 0 + (i/(double)arcSamplesQuarter)*(System.Math.PI/2.0);
                double x = innerHalfW + r*System.Math.Cos(ang);
                double y = r*System.Math.Sin(ang);
                pts.Add((x,y));
            }
            // BOTTOM flat edge (y=+halfH) right inner to left inner
            for(int i=0;i<=flatSamples;i++)
            {
                double t = flatSamples==0?0: i/(double)flatSamples;
                double x = innerHalfW - t * (2*innerHalfW);
                pts.Add((x, halfH));
            }
            // Left bottom quarter arc: center (-innerHalfW,0), angles 90 to 180 deg
            for(int i=0;i<=arcSamplesQuarter;i++)
            {
                double ang = System.Math.PI/2.0 + (i/(double)arcSamplesQuarter)*(System.Math.PI/2.0);
                double x = -innerHalfW + r*System.Math.Cos(ang);
                double y = r*System.Math.Sin(ang);
                pts.Add((x,y));
            }
            // Left top quarter arc: angles 180 to 270 deg
            for(int i=0;i<=arcSamplesQuarter;i++)
            {
                double ang = System.Math.PI + (i/(double)arcSamplesQuarter)*(System.Math.PI/2.0);
                double x = -innerHalfW + r*System.Math.Cos(ang);
                double y = r*System.Math.Sin(ang);
                pts.Add((x,y));
            }
            return pts;
        }

        // Find closest point on boundary to a ray direction
        private (double x, double y) FindClosestBoundaryPoint(List<(double x, double y)> boundaryPoints, double dirX, double dirY)
        {
            double bestDot = double.MinValue;
            (double x, double y) bestPt = (0,0);
            // Precompute perpendicular direction for tie-breaking
            double perpX = -dirY; double perpY = dirX;
            const double dotEps = 1e-6;
            double bestPerpAbs = double.MaxValue;
            foreach(var pt in boundaryPoints)
            {
                double dot = pt.x * dirX + pt.y * dirY;
                if(dot > bestDot + dotEps)
                {
                    // Clear winner
                    bestDot = dot;
                    bestPt = pt;
                    double perp = pt.x * perpX + pt.y * perpY;
                    bestPerpAbs = System.Math.Abs(perp);
                }
                else if(System.Math.Abs(dot - bestDot) <= dotEps)
                {
                    // Tie: choose point with smaller perpendicular projection magnitude (closer to middle of flat)
                    double perp = pt.x * perpX + pt.y * perpY;
                    double perpAbs = System.Math.Abs(perp);
                    if(perpAbs < bestPerpAbs - 1e-9)
                    {
                        bestPt = pt;
                        bestPerpAbs = perpAbs;
                    }
                }
            }
            return bestPt;
        }

        private void ArrangeSubtoolPosition(Border maxIcon, Border orbitNode, double angleRad, double orbitRadius)
        {
            if (!subtoolVisible.Contains(orbitNode)) return;
            if (!subtoolMap.TryGetValue(orbitNode, out var sub)) return;

            var nodeBounds = AbsoluteLayout.GetLayoutBounds(orbitNode);
            double nodeCenterX = nodeBounds.X + nodeBounds.Width / 2.0;
            double nodeCenterY = nodeBounds.Y + nodeBounds.Height / 2.0;

            // Prefer actual arranged size when available, then WidthRequest/HeightRequest, then measure
            double width = sub.Width > 0 ? sub.Width : (sub.WidthRequest > 0 ? sub.WidthRequest : 0);
            double height = sub.Height > 0 ? sub.Height : (sub.HeightRequest > 0 ? sub.HeightRequest : 0);
            if (width <= 0 || height <= 0)
            {
                try
                {
                    var measured = sub.Measure(double.PositiveInfinity, double.PositiveInfinity);
                    if (measured.Width > 0) width = measured.Width;
                    if (measured.Height > 0) height = measured.Height;
                }
                catch { }
            }
            if (width <= 0 || height <= 0) return;

            // Direction from max icon center to orbit node center
            var maxB = AbsoluteLayout.GetLayoutBounds(maxIcon);
            double maxCenterX = maxB.X + maxB.Width / 2.0;
            double maxCenterY = maxB.Y + maxB.Height / 2.0;
            double dirX = nodeCenterX - maxCenterX;
            double dirY = nodeCenterY - maxCenterY;
            double dirMag = System.Math.Sqrt(dirX * dirX + dirY * dirY);
            if (dirMag < 1e-9) return;
            dirX /= dirMag; dirY /= dirMag;

            // Orbit anchor: edge of orbit node
            double orbitNodeRadius = orbitNode.WidthRequest / 2.0 - orbitNode.StrokeThickness / 2.0;
            if (orbitNodeRadius < 0) orbitNodeRadius = 0;
            double anchorX = nodeCenterX + dirX * orbitNodeRadius;
            double anchorY = nodeCenterY + dirY * orbitNodeRadius;

            // Compute inward distance using sampled boundary if possible (gives better interpolation on true pills)
            double distInward = 0;
            try
            {
                var pts = GetSampledBoundary(sub, width, height, 144);
                if (pts != null && pts.Count > 0)
                {
                    // Find boundary point most aligned opposite to direction (point on sub facing the orbit node)
                    var bp = FindClosestBoundaryPoint(pts, -dirX, -dirY);
                    distInward = System.Math.Sqrt(bp.x * bp.x + bp.y * bp.y);
                }
                else
                {
                    distInward = PillBoundaryDistance(sub, width, height, -dirX, -dirY);
                }
            }
            catch
            {
                distInward = PillBoundaryDistance(sub, width, height, -dirX, -dirY);
            }

            // Target center for the subtool so its inward boundary meets the anchor
            double targetCenterX = anchorX + dirX * distInward;
            double targetCenterY = anchorY + dirY * distInward;

            // Smoothing: blend with previous frame to reduce jitter when rotating quickly
            double smoothedX = targetCenterX; double smoothedY = targetCenterY;
            if (_prevBoundaryOffset.TryGetValue(sub, out var prev))
            {
                // Use an adaptive smoothing factor based on movement to keep stable but responsive
                double dx = targetCenterX - prev.bx; double dy = targetCenterY - prev.by;
                double move = System.Math.Sqrt(dx * dx + dy * dy);
                double alpha = 0.35; // default smoothing
                if (move > 6) alpha = 0.6; // more responsive when moving faster
                if (move < 0.5) alpha = 0.12; // heavier smoothing when nearly stationary
                smoothedX = prev.bx * (1 - alpha) + targetCenterX * alpha;
                smoothedY = prev.by * (1 - alpha) + targetCenterY * alpha;
            }
            _prevBoundaryOffset[sub] = (smoothedX, smoothedY);

            double sx = smoothedX - width / 2.0; double sy = smoothedY - height / 2.0;
            AbsoluteLayout.SetLayoutBounds(sub, new Rect(System.Math.Round(sx), System.Math.Round(sy), width, height));

            // Compute green marker straightforwardly (same distance as used for placement)
            double greenX = smoothedX + (-dirX) * distInward;
            double greenY = smoothedY + (-dirY) * distInward;
            UpdateDebugMarkers(orbitNode, anchorX, anchorY, greenX, greenY);
        }

        // Returns a cached sampled boundary for the given sub + size. Recomputes when size changes.
        private List<(double x,double y)> GetSampledBoundary(Border sub, double width, double height, int sampleCount)
        {
            if(width <= 0 || height <= 0)
            {
                try
                {
                    var measured = sub.Measure(double.PositiveInfinity, double.PositiveInfinity);
                    if(measured.Width > 0) width = measured.Width;
                    if(measured.Height > 0) height = measured.Height;
                }
                catch { }
                if(width <= 0 || height <= 0) return new List<(double,double)>();
            }

            if(_boundaryCache.TryGetValue(sub, out var cache))
            {
                if(System.Math.Abs(cache.w - width) < 0.5 && System.Math.Abs(cache.h - height) < 0.5)
                    return cache.pts;
            }

            List<(double x,double y)> pts;
            // Prefer dense sampling for true pills (endcaps semicircles) to accurately snap arcs and flats
            if(sub.StrokeShape is RoundRectangle rr)
            {
                double halfH = height/2.0;
                double r = rr.CornerRadius.TopLeft; if(r < 0) r = 0;
                // If corner radius equals half height (true pill), use dense sampling
                if(System.Math.Abs(r - halfH) < 0.001)
                {
                    pts = DenseSamplePillBoundary(sub, width, height);
                }
                else
                {
                    // For larger pills increase sampling resolution for flats/corners
                    int effective = sampleCount;
                    if(width > 200 || height > 80) effective = sampleCount * 2;
                    pts = SamplePillBoundary(sub, width, height, effective);
                }
            }
            else if(sub.StrokeShape is Ellipse)
            {
                // ellipse sampling is cheap
                pts = SamplePillBoundary(sub, width, height, sampleCount);
            }
            else
            {
                pts = SamplePillBoundary(sub, width, height, sampleCount);
            }
             _boundaryCache[sub] = (width, height, pts);
             return pts;
        }

        // Invalidate cache for a sub when its size changes externally
        private void InvalidateSubtoolBoundaryCache(Border sub)
        {
            if(_boundaryCache.ContainsKey(sub)) _boundaryCache.Remove(sub);
        }
    }
}
