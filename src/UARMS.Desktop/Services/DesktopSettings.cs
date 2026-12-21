using System.IO;

namespace UARMS.Desktop.Services;

// Persist only a successfully used HTTPS server address, never credentials or tokens.
internal static class DesktopSettings
{
    private static string Location => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UARMS","server-address.txt");
    public static string LoadAddress()
    {
        try
        {
            if(File.Exists(Location)&&new FileInfo(Location).Length<=1024)
            {
                var value=File.ReadAllText(Location);
                if(ServerClient.TryParseAddress(value,out var uri)&&uri is not null)return uri.GetLeftPart(UriPartial.Authority);
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        return "https://localhost:7243";
    }
    public static void SaveAddress(Uri uri)
    {
        if(!ServerClient.TryParseAddress(uri.AbsoluteUri,out _))return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
            File.WriteAllText(Location,uri.GetLeftPart(UriPartial.Authority));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
    }
}
