using System;
using UnityEngine;

namespace WarStrategy
{
    public sealed class InterfaceInk
    {
        public static readonly Color Back=RGB(16,25,30),Panel=RGB(25,39,45),Panel2=RGB(37,53,59),Edge=RGB(65,84,89),
            Dim=RGB(166,185,183),Paper=RGB(240,238,222),Accent=RGB(232,188,113),Blue=RGB(102,205,233),Red=RGB(243,129,103);
        readonly FieldIcons icons=new FieldIcons();
        Texture2D scrim;
        public void Dispose(){icons.Dispose();if(scrim)UnityEngine.Object.Destroy(scrim);}
        public void MenuShade(Rect rect){
            if(!scrim){const int n=128;scrim=new Texture2D(1,n,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var pixels=new Color32[n];for(int i=0;i<n;i++)pixels[i]=new Color(.025f,.045f,.057f,Mathf.Pow(1f-i/(n-1f),1.35f)*.89f);
                scrim.SetPixels32(pixels);scrim.Apply(false,true);}
            GUI.DrawTexture(rect,scrim);
        }
        public void Icon(Rect r,int id){Texture2D tile=icons.Get(id);if(tile)GUI.DrawTexture(r,tile,ScaleMode.ScaleToFit,true);}
        readonly GUIStyle text=new GUIStyle(),button=new GUIStyle();readonly GUIContent content=new GUIContent();
        public static Color RGB(int r,int g,int b)=>new Color(r/255f,g/255f,b/255f,1);
        public InterfaceInk(){text.richText=false;text.clipping=TextClipping.Clip;text.wordWrap=false;button.normal.textColor=Color.clear;}
        public void Fill(Rect r,Color c){Color old=GUI.color;GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;}
        public void Line(Vector2 a,Vector2 b,Color col,float thick=1){
            Matrix4x4 prev=GUI.matrix;float angle=Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg;GUIUtility.RotateAroundPivot(angle,a);Fill(new Rect(a.x,a.y,Vector2.Distance(a,b),thick),col);GUI.matrix=prev;}
        public void Box(Rect r,Color c){Fill(r,Edge);Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),c);}
        public void Text(Rect r,string label,int size,Color c,FontStyle weight=FontStyle.Normal,TextAnchor anchor=TextAnchor.MiddleLeft){
            float density=CommandUI.ScaleFor(Screen.width,Screen.height);text.font=GUI.skin.font;text.fontSize=Mathf.RoundToInt(size*density);text.fontStyle=weight;text.alignment=anchor;
            text.normal.textColor=QualitySettings.activeColorSpace==ColorSpace.Linear?c.gamma:c;
            // Scroll views change the clip origin. Preserve the window-space anchor when rendering native-size glyphs.
            Vector2 anchorInWindow=GUIUtility.GUIToScreenPoint(r.position);var old=GUI.matrix;GUI.matrix=old*Matrix4x4.Scale(new Vector3(1/density,1/density,1));
            Vector2 at=GUIUtility.ScreenToGUIPoint(anchorInWindow);GUI.Label(new Rect(at.x,at.y,r.width*density,r.height*density),label,text);GUI.matrix=old;
        }
        public bool Button(Rect r,string label,string tip,bool selected=false,bool primary=false,int icon=-1){
            bool enabled=GUI.enabled,over=enabled&&r.Contains(Event.current.mousePosition);
            bool down=over&&UnityEngine.InputSystem.Mouse.current!=null&&UnityEngine.InputSystem.Mouse.current.leftButton.isPressed;
            Color face=primary?(down?RGB(186,141,79):over?RGB(251,213,145):Accent):selected?RGB(57,69,65):over?RGB(55,72,77):Panel2;
            if(down&&!primary)face=RGB(28,42,47);Fill(r,selected||primary?Accent:over?Dim:Edge);
            Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),enabled?face:Panel);
            if(selected&&!primary)Fill(new Rect(r.x+1,r.y+1,3,r.height-2),Accent);
            Rect labelRect=new Rect(r.x+5,r.y+(down?1:0),r.width-10,r.height);
            if(icon>=0){float size=Mathf.Min(r.height-3,r.width*.255f);Icon(new Rect(r.x+3,r.y+(r.height-size)/2,size,size),icon);
                labelRect.x+=size+1;labelRect.width-=size;}
            int font=label.Length*6.3f>labelRect.width?10:label.Length*7.1f>labelRect.width?11:13;
            Text(labelRect,label,font,!enabled?Dim:primary?Back:selected?Accent:Paper,FontStyle.Bold,icon>=0?TextAnchor.MiddleLeft:TextAnchor.MiddleCenter);
            content.text="";content.tooltip=tip;return GUI.Button(r,content,button);
        }
        public void Key(Rect r,string key){Box(r,Panel2);Text(r,key,11,Dim,FontStyle.Bold,TextAnchor.MiddleCenter);}
        public void Emblem(float x,float y,float size){
            Vector2 a=new Vector2(x,y+size*.68f),b=new Vector2(x+size*.48f,y),c=new Vector2(x+size,y+size*.68f);
            Line(a,b,Accent,3);Line(b,c,Accent,3);Line(a+Vector2.down*size*.26f,b+Vector2.down*size*.26f,Accent,2);Line(b+Vector2.down*size*.26f,c+Vector2.down*size*.26f,Accent,2);
        }
    }
    public sealed class MapChart:IDisposable
    {
        public readonly Texture2D Texture;public readonly BattleMap Map;readonly Color32[] basePixels,live;readonly int n;
        float next;
        public MapChart(BattleMap m,int resolution){
            Map=m;n=resolution;basePixels=new Color32[n*n];live=new Color32[n*n];
            Texture=new Texture2D(n,n,TextureFormat.RGBA32,false){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){Vector2 p=new Vector2((x+.5f)/n*m.Size,(y+.5f)/n*m.Size);float h=m.Height(p),alt=Mathf.Abs(h);
                Color c=h<0?Color.Lerp(InterfaceInk.RGB(21,55,68),InterfaceInk.RGB(45,92,96),Mathf.Clamp01(1+h/38)):
                    Color.Lerp(InterfaceInk.RGB(64,90,82),InterfaceInk.RGB(121,132,102),Mathf.InverseLerp(0,100,h));
                float interval=h<0?8:9;float contour=Mathf.Abs(Mathf.Repeat(alt+interval*.5f,interval)-interval*.5f);
                c=Color.Lerp(c,h<0?InterfaceInk.RGB(81,127,130):InterfaceInk.RGB(175,179,139),Mathf.Clamp01(1-contour/1.1f)*.66f);
                if(Mathf.Abs(h)<1.5f)c=InterfaceInk.RGB(177,184,145);
                if(m.Woods[m.Cell(p)]==1)c*=.85f;basePixels[y*n+x]=c;}
            Texture.SetPixels32(basePixels);Texture.Apply(false);
        }
        public void Refresh(World w){
            if(Time.unscaledTime<next)return;next=Time.unscaledTime+.45f;int fog=w.Fog.N;
            for(int z=0;z<n;z++)for(int x=0;x<n;x++){int i=z*n+x;Color32 c=basePixels[i];byte v=w.Fog.Reveal?(byte)255:w.Fog.Pixels[0][(z*fog/n)*fog+x*fog/n];
                if(v==0)live[i]=new Color32(13,26,32,255);else if(v<255)live[i]=new Color32((byte)(c.r*.48f),(byte)(c.g*.55f),(byte)(c.b*.57f),255);else live[i]=c;}
            for(int j=0;j<w.S.Alive;j++){ref Entity e=ref w.S.E[w.S.Live[j]];if(e.Team==1&&!w.Fog.Display(e.P))continue;
                int x=Mathf.Clamp((int)(e.P.x*n/Map.Size),0,n-1),z=Mathf.Clamp((int)(e.P.y*n/Map.Size),0,n-1);live[z*n+x]=e.Team==0?InterfaceInk.Blue:InterfaceInk.Red;}
            Texture.SetPixels32(live);Texture.Apply(false);
        }
        public void Dispose(){UnityEngine.Object.Destroy(Texture);}
    }
}
