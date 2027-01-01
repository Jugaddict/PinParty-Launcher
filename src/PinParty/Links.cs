using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PinParty
{
    /// <summary>Passes pinparty: links from a second start to the copy that is already running.</summary>
    static class Links
    {
        const int MaxLength = 2048;
        static readonly SecurityIdentifier User = WindowsIdentity.GetCurrent().User;
        static readonly string Pipe = "PinParty-" + User.Value;

        public static bool IsLink(string text) =>
            text != null && text.Length <= MaxLength && text.StartsWith("pinparty:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(text, UriKind.Absolute, out _);

        /// <summary>An empty message means "come to the front".</summary>
        public static void Send(string link)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.Out))
                {
                    pipe.Connect(3000);
                    var bytes = Encoding.UTF8.GetBytes(link ?? "");
                    pipe.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception e) when (e is TimeoutException || e is IOException || e is UnauthorizedAccessException) { }
        }

        public static async Task Listen(Action<string> received, CancellationToken cancel)
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    using (var pipe = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security))
                    {
                        await pipe.WaitForConnectionAsync(cancel);
                        var buffer = new byte[MaxLength + 1];
                        int length = 0, read;
                        while (length < buffer.Length && (read = await pipe.ReadAsync(buffer, length, buffer.Length - length, cancel)) > 0) length += read;
                        var link = Encoding.UTF8.GetString(buffer, 0, length);
                        if (length == 0 || IsLink(link)) received(link);
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (IOException) { await Task.Delay(500); }
            }
        }
    }
}
