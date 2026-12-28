// REQ-024: the installer, the desktop settings and the login autostart must
// agree on the library directory. SetRoot used to accept a case variant such as
// "anime" and write it verbatim, while Configure on the next start required the
// exact spelling "Anime", so the app failed to start (including --tray login).
static partial class DesktopTests {
    internal static void ExerciseHostLibraryPath(){
        string originalPointer=File.ReadAllText("library.path");
        string originalRoot=Host.Root;
        try{
            string root=Path.GetFullPath(".");
            // Legacy pointers written by an older settings path could use another case.
            string legacy=Path.Combine(root,"Legacy Library","anime");
            File.WriteAllText("library.path",legacy);
            Host.Configure();
            Check(String.Equals(Host.Root,legacy,StringComparison.OrdinalIgnoreCase),"legacy case-variant library path loads at startup");

            // The settings/tray pickers accept a folder whose leaf is any case;
            // SetRoot must store the canonical "Anime" spelling used by Host and the installer.
            string chosen=Path.Combine(root,"User Chosen","anime");
            Host.SetRoot(chosen);
            string canonical=Path.Combine(root,"User Chosen","Anime");
            Check(String.Equals(Host.Root,canonical,StringComparison.Ordinal)&&
                File.ReadAllText("library.path")==canonical,"library root saves the canonical Anime spelling");

            // A restart reads the saved pointer back with the same root.
            Host.Configure();
            Check(String.Equals(Host.Root,canonical,StringComparison.Ordinal),"saved library path survives a restart");

            // Other leaves are still rejected by both entry points.
            bool rejected=false;
            try{Host.SetRoot(Path.Combine(root,"Not Anime","Videos"));}catch(InvalidDataException){rejected=true;}
            Check(rejected&&String.Equals(Host.Root,canonical,StringComparison.Ordinal)&&File.ReadAllText("library.path")==canonical,
                "SetRoot rejects a non-Anime folder without changing the saved root");
            File.WriteAllText("library.path",Path.Combine(root,"Legacy Library","Videos"));
            rejected=false;
            try{Host.Configure();}catch(InvalidDataException){rejected=true;}
            Check(rejected,"Configure still rejects a non-Anime library leaf");
        }finally{
            File.WriteAllText("library.path",originalPointer);
            Host.Configure();
            if(!String.Equals(Host.Root,originalRoot,StringComparison.Ordinal))throw new InvalidDataException("library root was not restored");
            if(File.ReadAllText("library.path")!=originalPointer)throw new InvalidDataException("library pointer was not restored");
        }
    }
}
