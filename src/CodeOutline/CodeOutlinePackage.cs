using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CodeOutline
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("Code Outline", "가벼운 C# 개요 창", "1.0")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    // 기본 위치: 솔루션 탐색기와 같은 탭 그룹
    [ProvideToolWindow(typeof(OutlineToolWindow), Style = VsDockStyle.Tabbed, Window = "3ae79031-e1bc-11d0-8f78-00a0c9110057")]
    [Guid(PackageGuidString)]
    public sealed class CodeOutlinePackage : AsyncPackage
    {
        public const string PackageGuidString = "06766814-3ded-4f10-9191-77291d7a0973";
        public static readonly Guid CommandSet = new Guid("0b4759d8-5248-4543-becd-472e6ab6dda3");
        public const int ShowOutlineCommandId = 0x0100;

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (await GetServiceAsync(typeof(IMenuCommandService)) is OleMenuCommandService mcs)
            {
                var cmd = new MenuCommand((s, e) => JoinableTaskFactory.RunAsync(ShowAsync), new CommandID(CommandSet, ShowOutlineCommandId));
                mcs.AddCommand(cmd);
            }
        }

        async Task ShowAsync()
        {
            var window = await ShowToolWindowAsync(typeof(OutlineToolWindow), 0, true, DisposalToken);
            if (window?.Frame == null) throw new NotSupportedException("Code Outline 창을 만들 수 없습니다.");
        }
    }
}
