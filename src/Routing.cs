using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace ModelDrawer
{
    internal static class Routing
    {
        public static double Clamp(double x,double lo,double hi) => Math.Max(lo,Math.Min(hi,x));
        public static bool Horizontal(Vector normal) => normal.X != 0;
        public static Vector Normal(string side)
        {
            switch (side)
            {
                case "left": return new Vector(-1,0);
                case "top": return new Vector(0,-1);
                case "bottom": return new Vector(0,1);
                default: return new Vector(1,0);
            }
        }
        static List<Point> Simplify(IEnumerable<Point> source)
        {
            var pts=new List<Point>();
            foreach (var p in source)
            {
                if (pts.Count>0 && (pts[pts.Count-1]-p).LengthSquared < .001) continue;
                while (pts.Count>=2)
                {
                    Vector a=pts[pts.Count-1]-pts[pts.Count-2], b=p-pts[pts.Count-1];
                    if (Math.Abs(Vector.CrossProduct(a,b))>.001 || Vector.Multiply(a,b)<0) break;
                    pts.RemoveAt(pts.Count-1);
                }
                pts.Add(p);
            }
            return pts;
        }
        static bool Crosses(Point a,Point b,Rect r)
        {
            if (Math.Abs(a.X-b.X)<.01)
                return a.X>r.Left && a.X<r.Right && Math.Max(a.Y,b.Y)>r.Top && Math.Min(a.Y,b.Y)<r.Bottom;
            return a.Y>r.Top && a.Y<r.Bottom && Math.Max(a.X,b.X)>r.Left && Math.Min(a.X,b.X)<r.Right;
        }
        public static List<Point> Points(Point start,Vector sn,Point end,Vector en,string route,double step,IList<Rect> obstacles)
        {
            if (route=="direct")
            {
                double stub=Math.Max(23,step);
                return Simplify(new[] { start,start+sn*stub,end+en*stub,end });
            }
            Point b=start+sn*step, y=end+en*step;
            var xs=new HashSet<double> { b.X,y.X,(b.X+y.X)/2 };
            var ys=new HashSet<double> { b.Y,y.Y,(b.Y+y.Y)/2 };
            var region=new Rect(b,y); region.Inflate(step*3,step*3);
            var blocks=obstacles.Where(r=>r.IntersectsWith(region)).ToList();
            foreach (var r in blocks)
            {
                xs.Add(r.Left-step); xs.Add(r.Right+step);
                ys.Add(r.Top-step); ys.Add(r.Bottom+step);
            }
            List<Point> best=null; double min=double.PositiveInfinity;
            Action<Point,Point> consider=(u,v)=>{
                var candidate=Simplify(new[] { start,b,u,v,y,end });
                double score=(candidate.Count-2)*step*.5;
                for (int i=1;i<candidate.Count;i++)
                {
                    var delta=candidate[i]-candidate[i-1]; score+=delta.Length;
                    if (i>1 && Vector.Multiply(delta,candidate[i-1]-candidate[i-2])<-.001) score+=10000;
                    foreach (var r in blocks) if (Crosses(candidate[i-1],candidate[i],r)) score+=100000;
                }
                if (score<min) { min=score; best=candidate; }
            };
            // Try the centre lanes first so equal-cost routes stay balanced.
            foreach (double x in xs.OrderBy(x=>Math.Abs(x-(b.X+y.X)/2))) consider(new Point(x,b.Y),new Point(x,y.Y));
            foreach (double row in ys.OrderBy(row=>Math.Abs(row-(b.Y+y.Y)/2))) consider(new Point(b.X,row),new Point(y.X,row));
            return best;
        }
        public static PathGeometry Smooth(IList<Point> pts,double radius)
        {
            var f=new PathFigure { StartPoint=pts[0],IsClosed=false,IsFilled=false };
            for (int i=1;i<pts.Count-1;i++)
            {
                Vector incoming=pts[i]-pts[i-1],outgoing=pts[i+1]-pts[i];
                double r=Math.Min(radius,Math.Min(incoming.Length,outgoing.Length)*.38);
                incoming.Normalize(); outgoing.Normalize();
                f.Segments.Add(new LineSegment(pts[i]-incoming*r,true));
                f.Segments.Add(new QuadraticBezierSegment(pts[i],pts[i]+outgoing*r,true));
            }
            if (pts.Count>1) f.Segments.Add(new LineSegment(pts[pts.Count-1],true));
            var path=new PathGeometry(new[] { f }); path.Freeze(); return path;
        }
        public static Geometry Beveled(Rect r,double corner)
        {
            double c=Math.Min(corner,Math.Min(r.Width,r.Height)/2);
            var g=new RectangleGeometry(r,c,c);
            g.Freeze(); return g;
        }
    }
}
