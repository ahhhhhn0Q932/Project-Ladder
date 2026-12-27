using ProjectLadder.App.Views;
using ProjectLadder.Data;

namespace ProjectLadder.App;

public class App : Application
{
    public App(LadderApp ladderApp)
    {
        MainPage = new NavigationPage(new HomePage(ladderApp))
        {
            BarTextColor = ThemeColors.Text(false),
            BackgroundColor = ThemeColors.Page(false),
        };
    }
}
