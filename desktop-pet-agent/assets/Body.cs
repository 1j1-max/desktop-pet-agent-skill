// Local FBX runtime. No Blender, DirectX SDK or model service is needed here.
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

internal struct Pose {
    public double Yaw, Tilt, Nod, Height, Lift, Drift, HeadYaw, HeadTip, HeadNod, Clip, Blend;
}

internal sealed class Body {
    internal readonly Viewport3D View = new Viewport3D();
    internal readonly bool CanLook;
    internal readonly double Duration, ModelHeight;
    internal int VertexCount;
    readonly Point3D hinge;
    readonly bool[] head;
    readonly Matrix3D[][] motion;
    readonly Matrix3D[] skin;
    readonly List<Part> parts = new List<Part>();
    readonly MatrixTransform3D root = new MatrixTransform3D();
    double lastYaw=999, lastTip, lastNod, lastClip=-1, lastBlend=-1;

    static double Float(BinaryReader r) {
        double x=r.ReadSingle();
        if(double.IsInfinity(x)||double.IsNaN(x)) throw new InvalidDataException();
        return x;
    }
    static int Size(BinaryReader r,int min,int max) {
        int n=r.ReadInt32();
        if(n<min||n>max)throw new InvalidDataException("Mesh data size");
        return n;
    }
    static Point3D Point3(BinaryReader r){return new Point3D(Float(r),Float(r),Float(r));}
    static Matrix3D Affine(BinaryReader r) {
        Point3D a=Point3(r);double x=Float(r);
        Point3D b=Point3(r);double y=Float(r);
        Point3D c=Point3(r);double z=Float(r);
        return new Matrix3D(a.X,b.X,c.X,0,a.Y,b.Y,c.Y,0,a.Z,b.Z,c.Z,0,x,y,z,1);
    }
    static Matrix3D Mix(Matrix3D a,Matrix3D b,double u){
        double v=1-u;
        return new Matrix3D(a.M11*v+b.M11*u,a.M12*v+b.M12*u,a.M13*v+b.M13*u,0,
            a.M21*v+b.M21*u,a.M22*v+b.M22*u,a.M23*v+b.M23*u,0,
            a.M31*v+b.M31*u,a.M32*v+b.M32*u,a.M33*v+b.M33*u,0,
            a.OffsetX*v+b.OffsetX*u,a.OffsetY*v+b.OffsetY*u,a.OffsetZ*v+b.OffsetZ*u,1);
    }
    static Material Surface(BinaryReader r){
        Color c=Color.FromRgb(r.ReadByte(),r.ReadByte(),r.ReadByte());
        int len=Size(r,0,64*1024*1024);
        Brush brush;
        if(len>0){
            var bmp=new BitmapImage();
            using(var mem=new MemoryStream(r.ReadBytes(len))){
                bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=mem;bmp.EndInit();bmp.Freeze();
            }
            brush=new ImageBrush(bmp){ViewportUnits=BrushMappingMode.Absolute, Viewport=new Rect(0,0,1,1),TileMode=TileMode.Tile};
        } else brush=new SolidColorBrush(c);
        brush.Freeze();
        var mat=new DiffuseMaterial(brush); mat.Freeze();return mat;
    }
    sealed class Part {
        readonly Point3D[] p;
        readonly Vector3D[] n;
        readonly ushort[] joint;
        readonly double[] weight;
        readonly MeshGeometry3D mesh;
        readonly MatrixTransform3D transform;
        readonly int rigid;
        public Part(BinaryReader r, Model3DGroup group,Body body) {
            var mat=Surface(r);
            int count=Size(r,1,8000000),indices=Size(r,3,18000000);
            body.VertexCount+=count;
            if(indices%3!=0)throw new InvalidDataException();
            p=new Point3D[count];n=new Vector3D[count];joint=new ushort[count*4];weight=new double[count*4];
            var uv=new PointCollection(count);
            for(int k=0;k<count;k++){
                p[k]=Point3(r);n[k]=new Vector3D(Float(r),Float(r),Float(r));
                uv.Add(new Point(Float(r),Float(r)));
                for(int j=0;j<4;j++){
                    ushort b=r.ReadUInt16();if(b>=body.skin.Length)throw new InvalidDataException();
                    joint[4*k+j]=b;
                }
                for(int j=0;j<4;j++)weight[4*k+j]=Float(r);
            }
            var ix=new Int32Collection(indices);
            for(int k=0;k<indices;k++)ix.Add(Size(r,0,count-1));
            ix.Freeze();uv.Freeze();
            mesh=new MeshGeometry3D{Positions=new Point3DCollection(p),Normals=new Vector3DCollection(n),TextureCoordinates=uv,TriangleIndices=ix};
            rigid=joint[0];
            for(int k=0;k<count;k++)if(joint[k*4]!=rigid||Math.Abs(weight[k*4]-1)>.00001){rigid=-1;break;}
            if(rigid>=0)mesh.Freeze();
            transform=new MatrixTransform3D();
            group.Children.Add(new GeometryModel3D(mesh,mat){BackMaterial=mat,Transform=transform});
        }
        public void Update(Matrix3D[] skin) {
            if(rigid>=0){ if(rigid>0) transform.Matrix=skin[rigid];return; }
            var pos=new Point3DCollection(p.Length);var normals=new Vector3DCollection(p.Length);
            for(int k=0;k<p.Length;k++){
                double x=0,y=0,z=0;var N=new Vector3D();
                for(int j=4*k;j<4*k+4;j++){
                    double w=weight[j];if(w<=0)continue;
                    var mat=skin[joint[j]];var P=mat.Transform(p[k]);
                    x+=P.X*w;y+=P.Y*w;z+=P.Z*w;N+=mat.Transform(n[k])*w;
                }
                pos.Add(new Point3D(x,y,z)); if(N.LengthSquared>1e-9)N.Normalize();normals.Add(N);
            }
            pos.Freeze();normals.Freeze();mesh.Positions=pos;mesh.Normals=normals;
        }
    }
    internal Body(){
        var stage=new Model3DGroup();
        var group=new Model3DGroup{Transform=root};stage.Children.Add(group);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("body.pet"))
        using(var r=new BinaryReader(stream)){
            if(new string(r.ReadChars(4))!="DPA1")throw new InvalidDataException("Invalid character");
            int count=Size(r,1,4096),frames=Size(r,0,100);
            Duration=Float(r);hinge=Point3(r);ModelHeight=Float(r);
            int batches=Size(r,1,30000);head=new bool[count];skin=new Matrix3D[count];
            for(int j=0;j<count;j++){head[j]=r.ReadByte()!=0;CanLook|=head[j];}
            motion=new Matrix3D[frames][];
            for(int k=0;k<frames;k++){
                motion[k]=new Matrix3D[count];
                for(int j=0;j<count;j++)motion[k][j]=Affine(r);
            }
            for(int j=0;j<batches;j++)parts.Add(new Part(r,group,this));
            if(stream.Position!=stream.Length)throw new InvalidDataException("Unexpected character bytes");
        }
        stage.Children.Add(new AmbientLight(Color.FromRgb(144,146,158)));
        stage.Children.Add(new DirectionalLight(Color.FromRgb(184,176,161),new Vector3D(.68,-.85,-.87)));
        stage.Children.Add(new DirectionalLight(Color.FromRgb(70,76,87),new Vector3D(-.95,.05,-.4)));
        stage.Children.Add(new DirectionalLight(Color.FromRgb(105,98,94),new Vector3D(.2,-.4,.86)));
        View.Camera=new OrthographicCamera(new Point3D(0,.30,5),new Vector3D(0,-.30,-5),new Vector3D(0,1,0),1.39);
        View.Children.Add(new ModelVisual3D{Content=stage});View.ClipToBounds=true;
        Set(new Pose());
    }
    static void Rotate(ref Matrix3D mat,double yaw,double tilt,double nod, Point3D pivot){
        mat.RotateAt(new Quaternion(new Vector3D(0,1,0),yaw),pivot);
        mat.RotateAt(new Quaternion(new Vector3D(1,0,0),nod),pivot);
        mat.RotateAt(new Quaternion(new Vector3D(0,0,1),tilt),pivot);
    }
    internal void Set(Pose s){
        var m=Matrix3D.Identity;
        m.ScaleAt(new Vector3D(1-s.Height*.31,1+s.Height,1-s.Height*.31),new Point3D(0,-ModelHeight/2,0));
        Rotate(ref m,s.Yaw,s.Tilt,s.Nod,new Point3D(0,-ModelHeight*.18,0));
        m.Translate(new Vector3D(s.Drift,s.Lift,0));root.Matrix=m;
        if(!CanLook&&Duration==0)return;
        if(Math.Abs(s.HeadYaw-lastYaw)+Math.Abs(s.HeadTip-lastTip)+Math.Abs(s.HeadNod-lastNod)<.16 &&
            Math.Abs(lastBlend-s.Blend)<.003 && (s.Blend<=0 || Math.Abs(s.Clip-lastClip)<.003))return;
        lastYaw=s.HeadYaw;lastTip=s.HeadTip;lastNod=s.HeadNod;lastClip=s.Clip;lastBlend=s.Blend;
        Matrix3D turn=Matrix3D.Identity;
        Rotate(ref turn,s.HeadYaw,s.HeadTip,s.HeadNod,hinge);
        double t=Math.Max(0,Math.Min(1,s.Clip))*(motion.Length-1);
        int frame=(int)Math.Floor(t);
        for(int j=0;j<skin.Length;j++){
            var a=Matrix3D.Identity;
            if(s.Blend>0&&motion.Length>1)
                a=Mix(a,Mix(motion[frame][j],motion[Math.Min(frame+1,motion.Length-1)][j],t-frame),s.Blend);
            if(head[j])a.Append(turn);skin[j]=a;
        }
        foreach(var part in parts)part.Update(skin);
    }
    internal void Capture(string filename,int size) {
        View.Measure(new Size(size,size));View.Arrange(new Rect(0,0,size,size));View.UpdateLayout();
        var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bmp.Render(View);
        var raw=new byte[size*size*4];bmp.CopyPixels(raw,size*4,0);
        int solid=0;
        for(int i=3;i<raw.Length;i+=4)if(raw[i]>70)solid++;
        if(solid<size*size/2000)throw new InvalidDataException("Empty render. Please check mesh orientation and scale.");
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Open(filename,FileMode.CreateNew))png.Save(f);
    }
}
