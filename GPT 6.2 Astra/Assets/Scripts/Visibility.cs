using System;
using System.Diagnostics;
using UnityEngine;

namespace WarStrategy
{
    public sealed class Visibility
    {
        readonly int n;
        readonly ushort[][] coverage;
        public readonly byte[][] Pixels;
        readonly int[] previous=new int[C.Slots],radii=new int[C.Types];
        readonly int[][] widths=new int[C.Types][];
        int cursor;
        public int N=>n;
        public bool Reveal;
        public Visibility(int size){
            n=size/C.FogCell;coverage=new[]{new ushort[n*n],new ushort[n*n]};Pixels=new[]{new byte[n*n],new byte[n*n]};
            Array.Fill(previous,-1);
            for(int k=0;k<C.Types;k++){
                int r=radii[k]=Mathf.RoundToInt(C.Stats[k].Vision/C.FogCell);widths[k]=new int[2*r+1];
                for(int y=-r;y<=r;y++)widths[k][y+r]=(int)Math.Sqrt(r*r-y*y);
            }
        }
        int Cell(Vector2 p)=>Mathf.Clamp((int)(p.y/C.FogCell),0,n-1)*n+Mathf.Clamp((int)(p.x/C.FogCell),0,n-1);
        public bool Visible(int team,Vector2 p)=>coverage[team][Cell(p)]!=0;
        public bool Explored(int team,Vector2 p)=>Pixels[team][Cell(p)]!=0;
        public bool Display(Vector2 p)=>Reveal||Visible(0,p);
        void Span(int lo,int hi,int row,int team,int delta){
            if(row<0||row>=n||lo>hi)return;lo=Math.Max(0,lo);hi=Math.Min(n-1,hi);
            var counts=coverage[team];var pixels=Pixels[team];int end=row*n+hi;
            for(int i=row*n+lo;i<=end;i++){ushort v=(ushort)(counts[i]+delta);counts[i]=v;pixels[i]=v>0?(byte)255:(byte)76;}
        }
        // Difference two circular scanlines. Moving one cell changes only the perimeter.
        void Change(int old,int now,Kind kind,int team){
            int k=(int)kind,r=radii[k];int[] w=widths[k];
            if(old<0||now<0){int p=old<0?now:old,x=p%n,y=p/n,sign=old<0?1:-1;
                for(int j=-r;j<=r;j++)Span(x-w[j+r],x+w[j+r],y+j,team,sign);return;}
            int ox=old%n,oy=old/n,nx=now%n,ny=now/n;
            if(Math.Abs(oy-ny)>2*r||Math.Abs(ox-nx)>2*r){Change(old,-1,kind,team);Change(-1,now,kind,team);return;}
            for(int y=Math.Min(oy,ny)-r;y<=Math.Max(oy,ny)+r;y++){
                int a=Math.Abs(y-oy)<=r?w[y-oy+r]:-1,b=Math.Abs(y-ny)<=r?w[y-ny+r]:-1;
                if(a<0){Span(nx-b,nx+b,y,team,1);continue;}if(b<0){Span(ox-a,ox+a,y,team,-1);continue;}
                Span(ox-a,Math.Min(ox+a,nx-b-1),y,team,-1);Span(Math.Max(ox-a,nx+b+1),ox+a,y,team,-1);
                Span(nx-b,Math.Min(nx+b,ox-a-1),y,team,1);Span(Math.Max(nx-b,ox+a+1),nx+b,y,team,1);
            }
        }
        public void Forget(int id,in Entity e){if(previous[id]>=0){Change(previous[id],-1,e.Kind,e.Team);previous[id]=-1;}}
        public void Observe(int id,in Entity e){int here=Cell(e.P);if(here==previous[id])return;Change(previous[id],here,e.Kind,e.Team);previous[id]=here;}
        public void Update(Entities s,bool full=false){
            long start=Stopwatch.GetTimestamp();int checkedCount=0;
            while(checkedCount<s.Alive){if(cursor>=s.Alive)cursor=0;int id=s.Live[cursor++];Observe(id,s.E[id]);checkedCount++;
                if(!full&&(checkedCount&7)==0&&(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency>=C.FogBudgetMs)break;}
        }
    }
}
