using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using UARMS.Contracts;
using UARMS.Desktop.ViewModels;
using Xunit;

namespace UARMS.Desktop.Tests;

public sealed class LayoutTests
{
    [Fact]
    public void LoginAndWorkspaceKeepActionsAndMessagesInSeparateRegions()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.InitializeComponent();
                var window = new MainWindow { WindowState = WindowState.Normal };
                var root = (Grid)window.Content;

                foreach (var (width, height) in new[] { (640d, 520d), (1280d, 800d), (1920d, 1080d) })
                {
                    window.Width = width;
                    window.Height = height;
                    window.DataContext = new PreviewModel(false);
                    Layout(root, width, height);
                    AssertBelow(window, root, "LoginButton", "LoginFeedback");

                    window.DataContext = new PreviewModel(true);
                    Element<RadioButton>(window, "HomeNav").IsChecked = true;
                    Layout(root, width, height);
                    AssertBelow(window, root, "WorkspaceHeader", "NavigationBar");
                    AssertBelow(window, root, "NavigationBar", "WorkspaceContent");
                    AssertBelow(window, root, "WorkspaceContent", "WorkspaceFeedback");
                    AssertDisjoint(window, root, "HeaderTitle", "LogoutButton");
                    Assert.Equal(width < 800 ? 1 : 3, Element<UniformGrid>(window, "AccountCards").Columns);

                    Element<RadioButton>(window,"AnnualNav").IsChecked=true;
                    Layout(root,width,height);
                    AssertBelow(window,root,"NavigationBar","AnnualPage");
                    Element<RadioButton>(window, "AdminNav").IsChecked = true;
                    Element<ToggleButton>(window, "UserFormToggle").IsChecked = true;
                    Layout(root, width, height);
                    AssertBelow(window, root, "ManagementHeading", "UserForm");
                    AssertBelow(window, root, "FormFields", "PasswordHint");
                    AssertBelow(window, root, "PasswordHint", "CreateUserButton");
                    AssertBelow(window, root, "UserForm", "UserListCard");
                    AssertDisjoint(window, root, "NewDisplayName", "NewUserName");
                    AssertDisjoint(window, root, "NewPassword", "NewRole");
                    Assert.Equal(width < 800 ? 1 : 2, Element<UniformGrid>(window, "FormFields").Columns);
                }

                var student=new StudentSearchRow(Guid.NewGuid(),"طالب تجريبي","T-1","فرع","قسم",1);
                var record=new StudentAnnualRecord(Guid.NewGuid(),"2025-2026","الأولى","الصباحية",null,"synthetic.xlsx","سجل",7,false,
                    [new AnnualGradeRow(4,"رياضيات","3","الدور الأول",7,"0","50","50")]);
                var detail=new AnnualRecordWindow(new StudentAnnualDetail(student,[record]));
                var picker=Assert.IsType<ComboBox>(detail.FindName("RecordPicker"));
                Assert.Equal(0,picker.SelectedIndex);
                Assert.Equal(record,picker.SelectedItem);
                detail.Close();
                var empty=new AnnualRecordWindow(new StudentAnnualDetail(student,[]));
                Assert.Equal(Visibility.Visible,Assert.IsType<Border>(empty.FindName("EmptyCard")).Visibility);
                empty.Close();
                window.Close();
                app.Shutdown();
            }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "WPF layout verification timed out.");
        failure?.Throw();
    }

    private static T Element<T>(MainWindow window, string name) where T : FrameworkElement =>
        Assert.IsAssignableFrom<T>(window.FindName(name));

    private static void Layout(Grid root, double width, double height)
    {
        var size = new Size(width, height);
        // Resolve data bindings and allow the adaptive columns to invalidate the first layout.
        for (int pass = 0; pass < 4; pass++)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.DataBind, new Action(() => { }));
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
        }
    }

    private static Rect Bounds(MainWindow window, Grid root, string name)
    {
        var element = Element<FrameworkElement>(window, name);
        Assert.True(element.ActualWidth > 0 && element.ActualHeight > 0, $"{name} has no visible layout.");
        return element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
    }

    private static void AssertBelow(MainWindow window, Grid root, string upper, string lower)
    {
        var a = Bounds(window, root, upper);
        var b = Bounds(window, root, lower);
        Assert.True(a.Bottom <= b.Top + 1, $"{upper} overlaps {lower}: {a} and {b}");
    }

    private static void AssertDisjoint(MainWindow window, Grid root, string first, string second)
    {
        var overlap = Rect.Intersect(Bounds(window, root, first), Bounds(window, root, second));
        Assert.True(overlap.IsEmpty || overlap.Width <= 1 || overlap.Height <= 1,
            $"{first} overlaps {second}: {overlap}");
    }

    public sealed class PreviewModel(bool signedIn)
    {
        public bool IsSignedIn => signedIn;
        public bool IsSignedOut => !signedIn;
        public bool IsAdmin => signedIn;
        public bool CanWriteAcademics => signedIn;
        public bool HasPreview => false;
        public string AnnualQuery {get;set;}="";
        public string AnnualSearchMessage=>"اختبار البحث";
        public ObservableCollection<StudentSearchRow> AnnualSearchResults {get;}=new();
        public bool CanCommit => false;
        public RosterPreview? Preview => null;
        public AcademicDashboard Dashboard => new(1,1,1,Branches);
        public ObservableCollection<BranchSummary> Branches { get; } = new() { new BranchSummary(Guid.NewGuid(),"فرع تجريبي",1,1) };
        public ObservableCollection<DepartmentSummary> Departments { get; } = new();
        public ObservableCollection<StudentSummary> Students { get; } = new();
        public Guid? SelectedBranchId { get; set; }
        public Guid? SelectedDepartmentId { get; set; }
        public bool IsIdle => true;
        public bool IsBusy => false;
        public string StatusMessage => "تم تنفيذ العملية بنجاح، ويمكن الآن مراجعة إعدادات الحساب والاتصال بالخادم.";
        public string UserName => "synthetic-admin";
        public string DisplayName => "مستخدم تجريبي لاختبار ترتيب الواجهة";
        public string RoleLabel => "مدير النظام";
        public string ServerAddress { get; set; } = "https://localhost:7243";
        public IReadOnlyList<RoleOption> Roles { get; } =
            RoleNames.All.Select(x => new RoleOption(x, x)).ToArray();
        public ObservableCollection<UserRow> Users { get; } =
            new() { new UserRow("synthetic", "حساب تجريبي", "مشاهدة فقط") };
    }
}
