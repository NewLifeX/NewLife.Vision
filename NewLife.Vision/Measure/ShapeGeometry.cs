namespace NewLife.Vision.Measure;

/// <summary>由连通域边界点计算几何形状指标</summary>
/// <remarks>
/// 凸包用 Andrew 单调链；最小外接矩形用旋转卡壳在凸包边上取面积最小者；
/// 最小外接圆用 Ritter 增量近似，保证包住所有边界点，误差在像素级。
/// </remarks>
internal static class ShapeGeometry
{
    /// <summary>计算一个连通域的形状指标</summary>
    /// <param name="component">连通域，提供面积与包围盒</param>
    /// <param name="points">边界点，可重复</param>
    /// <param name="polygonTolerance">多边形逼近容差，小于等于 0 表示不做逼近</param>
    /// <returns>形状指标</returns>
    public static ShapeMeasurement Measure(ConnectedComponent component, List<VisionPoint> points, Double polygonTolerance)
    {
        var shape = new ShapeMeasurement
        {
            Area = component.Area,
            X = component.X,
            Y = component.Y,
            Width = component.Width,
            Height = component.Height,
            CenterX = component.CenterX,
            CenterY = component.CenterY,
            FillRatio = component.Width > 0 && component.Height > 0 ? (Double)component.Area / (component.Width * component.Height) : 0,
        };
        if (points == null || points.Count == 0) return shape;

        var hull = ConvexHull(points);
        shape.Perimeter = Perimeter(hull);
        if (shape.Perimeter > 0) shape.Circularity = 4 * Math.PI * shape.Area / (shape.Perimeter * shape.Perimeter);

        var rect = MinAreaRect(hull);
        shape.RectCenterX = rect.CenterX;
        shape.RectCenterY = rect.CenterY;
        shape.RectWidth = rect.Width;
        shape.RectHeight = rect.Height;
        shape.RectAngle = rect.Angle;
        if (rect.Height > 0) shape.AspectRatio = Math.Max(1, rect.Width / rect.Height);

        var circle = EnclosingCircle(hull);
        shape.CircleCenterX = circle.X;
        shape.CircleCenterY = circle.Y;
        shape.CircleRadius = circle.Radius;

        if (polygonTolerance > 0) shape.Polygon = Approximate(hull, polygonTolerance);

        return shape;
    }

    /// <summary>Douglas-Peucker 多边形逼近</summary>
    /// <param name="hull">凸包顶点，按顺序闭合</param>
    /// <param name="tolerance">点到直线的容差（像素）</param>
    /// <returns>逼近后的顶点</returns>
    public static List<VisionPoint> Approximate(List<VisionPoint> hull, Double tolerance)
    {
        if (hull.Count < 3 || tolerance <= 0) return new List<VisionPoint>(hull);

        var result = new List<VisionPoint> { hull[0] };
        Simplify(hull, 0, hull.Count - 1, tolerance, result);

        return result;
    }

    private static void Simplify(List<VisionPoint> points, Int32 start, Int32 end, Double tolerance, List<VisionPoint> output)
    {
        if (end <= start + 1)
        {
            output.Add(points[end]);
            return;
        }

        var first = points[start];
        var last = points[end];
        var dx = last.X - first.X;
        var dy = last.Y - first.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);

        var index = -1;
        var maxDistance = 0.0;
        for (var i = start + 1; i < end; i++)
        {
            var point = points[i];
            var distance = length < 1e-9
                ? Math.Sqrt((point.X - first.X) * (point.X - first.X) + (point.Y - first.Y) * (point.Y - first.Y))
                : Math.Abs(dy * (point.X - first.X) - dx * (point.Y - first.Y)) / length;
            if (distance <= maxDistance) continue;

            maxDistance = distance;
            index = i;
        }

        if (index < 0 || maxDistance <= tolerance)
        {
            output.Add(last);
            return;
        }

        Simplify(points, start, index, tolerance, output);
        Simplify(points, index, end, tolerance, output);
    }

    /// <summary>Andrew 单调链求凸包</summary>
    public static List<VisionPoint> ConvexHull(List<VisionPoint> points)
    {
        var sorted = new List<VisionPoint>(points);
        sorted.Sort((a, b) => a.X == b.X ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));

        var hull = new List<VisionPoint>(sorted.Count * 2);
        foreach (var point in sorted)
        {
            while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(point);
        }

        var lower = hull.Count + 1;
        for (var i = sorted.Count - 2; i >= 0; i--)
        {
            var point = sorted[i];
            while (hull.Count >= lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(point);
        }

        if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
        return hull;
    }

    /// <summary>求最小外接矩形</summary>
    public static (Double CenterX, Double CenterY, Double Width, Double Height, Double Angle) MinAreaRect(List<VisionPoint> hull)
    {
        if (hull.Count < 3) return (0, 0, 0, 0, 0);

        var bestArea = Double.MaxValue;
        var result = (CenterX: 0.0, CenterY: 0.0, Width: 0.0, Height: 0.0, Angle: 0.0);
        for (var i = 0; i < hull.Count; i++)
        {
            var current = hull[i];
            var next = hull[(i + 1) % hull.Count];
            var angle = Math.Atan2(next.Y - current.Y, next.X - current.X);
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);

            var minX = Double.MaxValue;
            var maxX = Double.MinValue;
            var minY = Double.MaxValue;
            var maxY = Double.MinValue;
            foreach (var point in hull)
            {
                var x = point.X * cos + point.Y * sin;
                var y = -point.X * sin + point.Y * cos;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

            var area = (maxX - minX) * (maxY - minY);
            if (area >= bestArea) continue;

            bestArea = area;
            var centerX = (minX + maxX) / 2;
            var centerY = (minY + maxY) / 2;
            result = (
                centerX * cos - centerY * sin,
                centerX * sin + centerY * cos,
                // 边界点按像素中心计，加 1 换算成像素跨度
                maxX - minX + 1,
                maxY - minY + 1,
                NormalizeAngle(angle * 180 / Math.PI));
        }

        // 统一成"宽为长边"的口径，角度跟着转 90°
        if (result.Height > result.Width)
        {
            var angle = result.Angle + 90;
            if (angle >= 90) angle -= 180;
            result = (result.CenterX, result.CenterY, result.Height, result.Width, NormalizeAngle(angle));
        }

        return result;
    }

    /// <summary>近似最小外接圆：先用 Ritter 取初值，再用 Badoiu–Clarkson 迭代收敛</summary>
    public static (Double X, Double Y, Double Radius) EnclosingCircle(List<VisionPoint> hull)
    {
        if (hull.Count == 0) return (0, 0, 0);

        var minX = Double.MaxValue;
        var maxX = Double.MinValue;
        var minY = Double.MaxValue;
        var maxY = Double.MinValue;
        foreach (var point in hull)
        {
            if (point.X < minX) minX = point.X;
            if (point.X > maxX) maxX = point.X;
            if (point.Y < minY) minY = point.Y;
            if (point.Y > maxY) maxY = point.Y;
        }

        var cx = (minX + maxX) / 2;
        var cy = (minY + maxY) / 2;
        var radius = 0.0;
        foreach (var point in hull)
        {
            var dx = point.X - cx;
            var dy = point.Y - cy;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance <= radius) continue;

            var next = (radius + distance) / 2;
            var offset = (distance - next) / distance;
            cx += dx * offset;
            cy += dy * offset;
            radius = next;
        }

        // 迭代把圆心往最远点方向挪，步长递减，快速逼近最小外接圆
        for (var i = 0; i < 200; i++)
        {
            var farthest = 0.0;
            var farX = cx;
            var farY = cy;
            foreach (var point in hull)
            {
                var dx = point.X - cx;
                var dy = point.Y - cy;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance <= farthest) continue;

                farthest = distance;
                farX = point.X;
                farY = point.Y;
            }

            radius = farthest;
            var step = 1.0 / (i + 2);
            cx += (farX - cx) * step;
            cy += (farY - cy) * step;
            if (farthest * step < 1e-3) break;
        }

        // 收尾：保证圆真正包住所有边界点
        var final = 0.0;
        foreach (var point in hull)
        {
            var dx = point.X - cx;
            var dy = point.Y - cy;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance > final) final = distance;
        }

        return (cx, cy, final);
    }

    private static Double Perimeter(List<VisionPoint> hull)
    {
        if (hull.Count < 2) return 0;

        var sum = 0.0;
        for (var i = 0; i < hull.Count; i++)
        {
            var current = hull[i];
            var next = hull[(i + 1) % hull.Count];
            var dx = next.X - current.X;
            var dy = next.Y - current.Y;
            sum += Math.Sqrt(dx * dx + dy * dy);
        }

        return sum;
    }

    private static Double Cross(VisionPoint o, VisionPoint a, VisionPoint b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

    private static Double NormalizeAngle(Double angle)
    {
        while (angle < -90) angle += 180;
        while (angle >= 90) angle -= 180;
        return Math.Round(angle, 1);
    }
}
