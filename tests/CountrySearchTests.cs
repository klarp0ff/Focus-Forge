using System;
using System.Linq;
using System.Windows.Forms;
using System.Reflection;
namespace Forge {
    internal static class CountrySearchTests {
        public static void Run(CountrySearch search){
            int initial=search.SelectedIndex;
            foreach(string q in new[]{"ger"," GER ","Герм","реЙх","третий","Deutschland","Germany","german reich","Third Reich"})
                if(!CountrySearch.Matches(q).Contains("GER"))throw new Exception("GER not found for "+q);
            if(!CountrySearch.LabelFor("GER").StartsWith(Lang.T("Третий рейх","German Reich"))||CountrySearch.Matches("  ?!? ").Any())throw new Exception("Country aliases");
            if(CountrySearch.Matches("Соединенные Штаты").First()!="USA"||CountrySearch.Matches("Англия").First()!="ENG")throw new Exception("Short names");
            var editor=search.Controls.OfType<TextBox>().Single();
            editor.Focus();
            int events=0;
            EventHandler counter=(o,e)=>events++;
            search.SelectedIndexChanged+=counter;
            editor.Text="ger";
            if(search.SelectedTag!="GER"||search.SelectedIndex==initial||events==0)throw new Exception("No tag selected");
            var key=typeof(CountrySearch).GetMethod("KeysInSearch",BindingFlags.NonPublic|BindingFlags.Instance);
            key.Invoke(search,new object[]{editor,new KeyEventArgs(Keys.Enter)});
            if(editor.Text!=CountrySearch.LabelFor("GER")||search.SelectedTag!="GER")throw new Exception("Tag completion");
            editor.Text="Герман";
            key.Invoke(search,new object[]{editor,new KeyEventArgs(Keys.Enter)});
            if(search.SelectedTag!="GER")throw new Exception("Country prefix");
            editor.Text="нет такого тега";
            if(search.SelectedTag!=null||search.SelectedIndex!=-1)throw new Exception("Used previous country on error");
            key.Invoke(search,new object[]{editor,new KeyEventArgs(Keys.Escape)});
            if(search.SelectedTag!="GER")throw new Exception("Cancel country edit");
            search.SelectedIndex=initial;
            search.SelectedIndexChanged-=counter;
            Console.WriteLine("0.4.2 search by name, alias and tag, completion and cancellation OK");
        }
    }
}
