using TqkRequestLab.Cli;

using CancellationTokenSource cts = new();
Console.CancelKeyPress += (_, e) =>
{
    // Ctrl+C lần đầu: dừng sau request đang chạy và vẫn in tổng kết.
    e.Cancel = true;
    cts.Cancel();
};
return await new CliApplication(Console.Out, Console.Error).RunAsync(args, cts.Token);
