using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
#if !NET
using System.Web.Script.Serialization;
#endif

namespace GameNotes {
#if !NET
    // All native audio buffers belong to the same worker. Avoid callbacks into managed code.
    sealed class Microphone : IDisposable {
        [StructLayout(LayoutKind.Sequential, Pack=2)]
        struct Format {
            public ushort encoding, channels;
            public uint rate, bytes;
            public ushort align, bits, extra;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Caps {
            public ushort mid, pid;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string name;
            public uint formats;
            public ushort channels, reserved;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public IntPtr data;
            public uint length, recorded;
            public UIntPtr user;
            public uint flags, loops;
            public IntPtr next, reserved;
        }
        [DllImport("winmm")] static extern uint waveInGetNumDevs();
        [DllImport("winmm",CharSet=CharSet.Unicode)] static extern uint waveInGetDevCapsW(UIntPtr id,out Caps caps,int size);
        [DllImport("winmm")] static extern int waveInOpen(out IntPtr h,uint id,ref Format fmt,IntPtr cb,IntPtr instance,uint flags);
        [DllImport("winmm")] static extern int waveInPrepareHeader(IntPtr h,IntPtr buf,int size);
        [DllImport("winmm")] static extern int waveInUnprepareHeader(IntPtr h,IntPtr buf,int size);
        [DllImport("winmm")] static extern int waveInAddBuffer(IntPtr h,IntPtr buf,int size);
        [DllImport("winmm")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm")] static extern int waveInClose(IntPtr h);
        [DllImport("winmm",CharSet=CharSet.Unicode)] static extern int waveInGetErrorTextW(int err,StringBuilder text,int size);

        public static string[] Names() {
            var names=new List<string>{"Windows default device"};
            for(uint i=0;i<waveInGetNumDevs();i++) {
                Caps caps;
                names.Add(waveInGetDevCapsW(new UIntPtr(i),out caps,Marshal.SizeOf(typeof(Caps)))==0 ? caps.name : "Input "+i);
            }
            return names.ToArray();
        }
        static void Check(int code) {
            if(code==0) return;
            var text=new StringBuilder(256);
            waveInGetErrorTextW(code,text,text.Capacity);
            throw new IOException("Microphone ("+code+") · "+text);
        }

        IntPtr device;
        const int Chunk=3200; // 100 ms of 16 kHz, signed 16-bit mono
        static readonly int Size=Marshal.SizeOf(typeof(Header));
        readonly List<IntPtr> buffers=new List<IntPtr>();
        int index;
        readonly Stopwatch last=Stopwatch.StartNew();
        public Microphone(int id) {
            var format=new Format{encoding=1,channels=1,rate=16000,bytes=32000,align=2,bits=16};
            Check(waveInOpen(out device,unchecked((uint)id),ref format,IntPtr.Zero,IntPtr.Zero,0));
            try {
                for(int i=0;i<40;i++) {
                    var p=Marshal.AllocHGlobal(Size+Chunk);
                    buffers.Add(p);
                    Marshal.StructureToPtr(new Header{data=IntPtr.Add(p,Size),length=Chunk},p,false);
                    Check(waveInPrepareHeader(device,p,Size));
                    Check(waveInAddBuffer(device,p,Size));
                }
                Check(waveInStart(device));
            } catch { Dispose(); throw; }
        }
        public byte[] Read() {
            IntPtr p=buffers[index];
            var header=(Header)Marshal.PtrToStructure(p,typeof(Header));
            if((header.flags&1)==0) {
                if(last.ElapsedMilliseconds>4000) throw new IOException("No audio signal. Check your microphone and restart the session.");
                return null;
            }
            last.Restart();
            var data=new byte[header.recorded];
            Marshal.Copy(header.data,data,0,data.Length);
            Check(waveInAddBuffer(device,p,Size));
            index=(index+1)%buffers.Count;
            return data;
        }
        public void Dispose() {
            if(device==IntPtr.Zero) return;
            waveInReset(device);
            foreach(var p in buffers)
                if(waveInUnprepareHeader(device,p,Size)==0) Marshal.FreeHGlobal(p);
            waveInClose(device);
            device=IntPtr.Zero;
        }
    }

#endif
    sealed class Speech : IDisposable {
#if NET
        const string Lib="vosk";
#else
        const string Lib="libvosk.dll";
#endif
        [DllImport(Lib)] static extern void vosk_set_log_level(int level);
        [DllImport(Lib)] static extern IntPtr vosk_model_new(string path);
        [DllImport(Lib)] static extern void vosk_model_free(IntPtr model);
        [DllImport(Lib)] static extern int vosk_model_find_word(IntPtr model,byte[] word);
        [DllImport(Lib)] static extern IntPtr vosk_recognizer_new(IntPtr model,float rate);
        [DllImport(Lib)] static extern void vosk_recognizer_set_max_alternatives(IntPtr recognizer,int count);
        [DllImport(Lib)] static extern int vosk_recognizer_accept_waveform(IntPtr recognizer,byte[] data,int length);
        [DllImport(Lib)] static extern IntPtr vosk_recognizer_result(IntPtr recognizer);
        [DllImport(Lib)] static extern IntPtr vosk_recognizer_partial_result(IntPtr recognizer);
        [DllImport(Lib)] static extern IntPtr vosk_recognizer_final_result(IntPtr recognizer);
        [DllImport(Lib)] static extern void vosk_recognizer_free(IntPtr recognizer);

        public class Alternative { public string text {get;set;} public double confidence {get;set;} }
        public class Result { public string partial {get;set;} public Alternative[] alternatives {get;set;} }
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        IntPtr model,engine;
        public readonly string Language;
        public Speech(string language,params string[] keywords) {
            Language=language=="de"?"de":"en";
            vosk_set_log_level(-1);
            model=vosk_model_new(Language=="de"?"vosk-model-small-de-0.15":"vosk-model-small-en-us-0.15");
            if(model==IntPtr.Zero) throw new IOException("Speech model missing. Extract the entire application folder.");
            try {
                foreach(string word in keywords)
                    if(vosk_model_find_word(model,Encoding.UTF8.GetBytes(word+"\0"))<0)
                        throw new ArgumentException("“"+word+"” is missing from this speech model. Choose another word or language.");
                engine=vosk_recognizer_new(model,16000);
                if(engine==IntPtr.Zero) throw new IOException("Could not start speech recognition.");
                vosk_recognizer_set_max_alternatives(engine,5);
            } catch {Dispose();throw;}
        }
        Result Parse(IntPtr ptr) {
            if(ptr==IntPtr.Zero) throw new IOException("Speech recognition interrupted.");
            int length=0;
            while(Marshal.ReadByte(ptr,length)!=0) length++;
            var bytes=new byte[length];
            Marshal.Copy(ptr,bytes,0,length);
            return json.Deserialize<Result>(Encoding.UTF8.GetString(bytes));
        }
        public Result Feed(byte[] chunk) {
            int end=vosk_recognizer_accept_waveform(engine,chunk,chunk.Length);
            if(end<0) throw new IOException("Could not read the audio signal.");
            return Parse(end>0 ? vosk_recognizer_result(engine) : vosk_recognizer_partial_result(engine));
        }
        public Result Flush() { return Parse(vosk_recognizer_final_result(engine)); }
        public void Dispose() {
            if(engine!=IntPtr.Zero) vosk_recognizer_free(engine);
            if(model!=IntPtr.Zero) vosk_model_free(model);
            model=engine=IntPtr.Zero;
        }
    }

    static class Wave {
        public static void Header(Stream stream) {
            int n=(int)Math.Max(0,stream.Length-44);
            stream.Position=0;
            using(var w=new BinaryWriter(stream,Encoding.ASCII,true)) {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(n+36);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write(65537);
                w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));w.Write(n);
            }
            stream.Position=stream.Length;
        }
#if !NET
        public static SoundPlayer Chime(params int[] notes) {
            var stream=new MemoryStream();
            Header(stream);
            using(var w=new BinaryWriter(stream,Encoding.ASCII,true))
                foreach(int hz in notes)
                    for(int i=0;i<1600;i++)
                        w.Write((short)(5400*Math.Sin(i*2*Math.PI*hz/16000)*Math.Sin(i*Math.PI/1600)));
            Header(stream);
            stream.Position=0;
            var player=new SoundPlayer(stream);
            player.Load();
            return player;
        }
#endif
    }
}
