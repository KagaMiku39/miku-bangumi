using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using NAudio.Wave;
using System.Text;

// Local Silero VAD v6.2, 16 kHz, 32 ms observations and 64 samples of left context.
// No transcript, extracted media or audio samples are persisted.
static partial class Timing {
    internal record SpeechFit(int ShiftMs,double Score,double Margin,int Spread,int Segments,bool Reliable);
    const int Frame=32;
    internal static InferenceSession OpenModel(){
        using var resource=typeof(Timing).Assembly.GetManifestResourceStream("Miku.speech.onnx")!;
        using var buffer=new MemoryStream();resource.CopyTo(buffer);
        using var opt=new SessionOptions{InterOpNumThreads=1,IntraOpNumThreads=1};
        return new InferenceSession(buffer.ToArray(),opt);
    }
    internal static float[] Speech(string file,CancellationToken token){
        using var audio=new MediaFoundationReader(file);
        if(audio.TotalTime.TotalMinutes is <2 or >60)throw new InvalidDataException("音轨长度超出范围");
        using var pcm=new MediaFoundationResampler(audio,new WaveFormat(16000,16,1)){ResamplerQuality=20};
        using var session=OpenModel();
        var input=new DenseTensor<float>(new[]{1,576});
        var state=new DenseTensor<float>(new[]{2,1,128});
        var args=new[]{NamedOnnxValue.CreateFromTensor("input",input),
            NamedOnnxValue.CreateFromTensor("state",state),
            NamedOnnxValue.CreateFromTensor("sr",new DenseTensor<long>(new long[]{16000},Array.Empty<int>()))};
        var samples=input.Buffer.Span;
        byte[] block=new byte[32768];int carry=0;
        var speech=new List<float>();
        while(speech.Count<3600000/Frame){
            token.ThrowIfCancellationRequested();
            int bytes=pcm.Read(block,carry,block.Length-carry);
            if(bytes<=0)break;
            int total=carry+bytes;
            for(int pos=0;pos+1024<=total;pos+=1024){
                samples[512..].CopyTo(samples);
                var chunk=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(block.AsSpan(pos,1024));
                for(int i=0;i<512;i++)samples[i+64]=chunk[i]/32768f;
                using var results=session.Run(args);
                speech.Add(results.First(r=>r.Name=="output").AsTensor<float>().GetValue(0));
                results.First(r=>r.Name=="stateN").AsTensor<float>().ToDenseTensor().Buffer.Span.CopyTo(state.Buffer.Span);
            }
            carry=total%1024;
            block.AsSpan(total-carry).CopyTo(block);
        }
        return speech.ToArray();
    }
    internal static SpeechFit? VoiceFit(float[] speech,byte[] ass,CancellationToken token){
        if(speech.Length<120000/Frame)return null;
        string text=new UTF8Encoding(false,true).GetString(ass);
        var lines=Ass.Matches(text);
        bool dialog=lines.Any(m=>m.Groups["style"].Value.StartsWith("Dial",StringComparison.OrdinalIgnoreCase));
        var mask=new bool[speech.Length+60000/Frame];
        foreach(System.Text.RegularExpressions.Match m in lines){
            var style=m.Groups["style"].Value;
            if(dialog&&!style.StartsWith("Dial",StringComparison.OrdinalIgnoreCase))continue;
            int a=Time(m.Groups["s"].Value),b=Time(m.Groups["e"].Value);
            if(b-a is <300 or >12000)continue;
            for(int i=a/Frame;i<Math.Min(mask.Length,b/Frame);i++)mask[i]=true;
        }
        var runs=new List<(int A,int B)>();
        for(int i=0;i<mask.Length;i++)if(mask[i]){
            int a=i;while(i<mask.Length&&mask[i])i++;
            runs.Add((a,i));
        }
        if(runs.Count<40||runs[^1].B-runs[0].A<120000/Frame)return null;
        // Correlate the occupancy of dialogue intervals with voice probability.
        // Prefix sums make the search depend on line count, not media length.
        double[] sum=new double[speech.Length+1],squares=new double[sum.Length];
        for(int i=0;i<speech.Length;i++){
            if(!float.IsFinite(speech[i]))return null;
            sum[i+1]=sum[i]+speech[i];squares[i+1]=squares[i]+speech[i]*speech[i];
        }
        double Score(int lag,int start,int end){
            int n=end-start,on=0;
            double cross=0,all=sum[end]-sum[start],varY=squares[end]-squares[start]-all*all/n;
            foreach(var (a,b) in runs){
                if(b+lag<=start)continue;
                if(a+lag>=end)break;
                int left=Math.Max(a+lag,start),right=Math.Min(b+lag,end);
                on+=right-left;cross+=sum[right]-sum[left];
            }
            if(on<n*.04||on>n*.96||varY<n*.01)return -1;
            return (cross-on*all/n)/Math.Sqrt(on*(1d-on/(double)n)*varY);
        }
        int range=60000/Frame;
        double[] values=new double[range*2+1];
        for(int lag=-range;lag<=range;lag++){
            if(lag%128==0)token.ThrowIfCancellationRequested();
            values[lag+range]=Score(lag,0,speech.Length);
        }
        int peak=Array.IndexOf(values,values.Max()),best=peak-range;
        double margin=values[peak]-values.Where((v,i)=>Math.Abs(i-peak)>32).Max();
        int earliest=best,latest=best,parts=0;
        for(int k=0;k<6;k++){
            int left=speech.Length*k/6,right=speech.Length*(k+1)/6;
            int local=Enumerable.Range(best-156,313).MaxBy(l=>Score(l,left,right));
            double strength=Score(local,left,right);
            if(strength<.16)continue;
            parts++;
            earliest=Math.Min(earliest,local);
            latest=Math.Max(latest,local);
        }
        // The full-track peak can sit halfway between drifting endpoints.
        int spread=(latest-earliest)*Frame;
        int shift=best*Frame;
        return new(shift,values[peak],margin,spread,parts,values[peak]>=.30&&margin>=.10&&parts>=5&&spread<=256&&Math.Abs(shift)<59500);
    }
}
