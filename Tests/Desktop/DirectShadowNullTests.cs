static partial class DesktopTests {
    static void ExerciseDirectShadowNullEntries(){
        string path="test-shadow-null.json";
        try{
            File.WriteAllText(path,"""{"bad":null,"valid":{"Result":"complete","Bytes":42}}""");
            var shadow=new DirectShadow(path);
            DesktopTests.Check(shadow.Outcomes.Count==1&&shadow.Outcomes["valid"].Hash=="valid"&&
                shadow.Outcomes["valid"].Result=="complete"&&shadow.Outcomes["valid"].Bytes==42,
                "null shadow cache entries are ignored while valid entries still load");
        }finally{if(File.Exists(path))File.Delete(path);}
    }
}
