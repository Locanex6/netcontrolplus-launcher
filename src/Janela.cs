// Janela do instalador (WPF, montada por codigo). As regras ficam no Motor; aqui so se pergunta e mostra.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Instalador
{
    public class Janela : Window
    {
        private static readonly Brush Fundo = Cor("#0b1416"), Lado = Cor("#111e21"), Campo = Cor("#16272b"), Linha = Cor("#22383d"), Texto = Cor("#e6f1f2"), Apagado = Cor("#9db3b6"), Marca = Cor("#2bc4c4"), Escuro = Cor("#062022"), Verde = Cor("#5fd08a"), Amarelo = Cor("#e8c04a"), Vermelho = Cor("#ff8a80");
        private static Brush Cor(string h) { var b = (Brush)new BrushConverter().ConvertFromString(h); b.Freeze(); return b; }
        private static readonly string[] Passos = { "Boas-vindas", "Este computador", "Pastas", "Loja e chave", "Verificação", "Instalação", "Pronto" };
        private static readonly string[] Dicas =
        {
            "Pode continuar usando o computador durante a instalação. Só não desligue.",
            "Na dúvida, escolha Servidor se este é o primeiro computador da loja.",
            "Se a pasta não existir, o instalador cria.",
            "A chave está no painel, na página da loja. Pode copiar e colar com os traços.",
            "Quando dá para resolver sem risco, o instalador resolve sozinho e mostra o que fez.",
            "Se algo falhar, tudo volta como estava antes e os dados da loja são mantidos.",
            "Guarde o código dos caixas: ele liga os outros computadores da loja a este.",
        };

        private readonly Escolhas _e; private readonly string _exe; private Motor _m; private int _passo; private bool _ocupado;
        private readonly StackPanel _nav = new StackPanel(), _corpo = new StackPanel(), _topo = new StackPanel(); private Panel _grade; private readonly DockPanel _pe = new DockPanel { LastChildFill = false }; private readonly TextBlock _dica = new TextBlock { TextWrapping = TextWrapping.Wrap }; private readonly ScrollViewer _rola;
        private List<Item> _itens; private StackPanel _lista; private ProgressBar _barra; private Button _principal;

        public Motor Motor { get { return _m; } }

        public Janela(Escolhas e, string exe)
        {
            _e = e; _exe = exe; Title = "Instalação do NetControlPlus"; Width = 940; Height = 680; MinWidth = 760; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Fundo; Foreground = Texto; FontFamily = new FontFamily("Segoe UI"); FontSize = 15; UseLayoutRounding = true;
            Resources = Estilos();
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var lado = new Border { Background = Lado, Padding = new Thickness(22, 26, 16, 20) }; var dl = new DockPanel();
            var logo = new StackPanel { Margin = new Thickness(0, 0, 0, 26) }; logo.Children.Add(new TextBlock { Text = "NetControlPlus", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Marca }); logo.Children.Add(new TextBlock { Text = "Gestão comercial e fiscal", FontSize = 13, Foreground = Apagado });
            DockPanel.SetDock(logo, Dock.Top); dl.Children.Add(logo); dl.Children.Add(_nav); lado.Child = dl; g.Children.Add(lado);
            var dir = new DockPanel { Margin = new Thickness(34, 28, 34, 22) }; Grid.SetColumn(dir, 1);
            DockPanel.SetDock(_pe, Dock.Bottom); dir.Children.Add(_pe);
            var bd = new Border { Background = Campo, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 14, 0, 16), Child = _dica }; DockPanel.SetDock(bd, Dock.Bottom); dir.Children.Add(bd);
            DockPanel.SetDock(_topo, Dock.Top); dir.Children.Add(_topo);
            _rola = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _corpo, Focusable = false }; dir.Children.Add(_rola); g.Children.Add(dir); Content = g;
            Closing += (s, a) => { if (_ocupado && _passo == 5) { a.Cancel = true; _dica.Text = "Espere terminar: fechar agora deixaria o programa pela metade."; } };
            Ir(0);
        }

        private static ResourceDictionary Estilos()
        {
            return (ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='TextBox'><Setter Property='Background' Value='#16272b'/><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='CaretBrush' Value='#e6f1f2'/><Setter Property='BorderBrush' Value='#5b7d83'/><Setter Property='Padding' Value='8,7'/><Setter Property='BorderThickness' Value='1'/></Style>
<Style TargetType='PasswordBox'><Setter Property='Background' Value='#16272b'/><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='CaretBrush' Value='#e6f1f2'/><Setter Property='BorderBrush' Value='#5b7d83'/><Setter Property='Padding' Value='8,7'/></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
<ToggleButton Focusable='False' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='b' Background='#16272b' BorderBrush='#5b7d83' BorderThickness='1'><Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0' Data='M0,0 L5,5 L10,0' Stroke='#e6f1f2' StrokeThickness='1.5'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#2bc4c4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
<ContentPresenter IsHitTestVisible='False' Margin='9,8,30,8' Content='{TemplateBinding SelectionBoxItem}' VerticalAlignment='Center'/>
<Border x:Name='f' BorderBrush='#2bc4c4' BorderThickness='0' IsHitTestVisible='False'/>
<Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'><Border Background='#16272b' BorderBrush='#5b7d83' BorderThickness='1' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='260'><ScrollViewer><ItemsPresenter/></ScrollViewer></Border></Popup></Grid>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='f' Property='BorderThickness' Value='2'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='Padding' Value='9,5'/><Style.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter Property='Background' Value='#24444a'/></Trigger></Style.Triggers></Style>
<Style TargetType='RadioButton'><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='Margin' Value='0,0,0,12'/><Setter Property='VerticalContentAlignment' Value='Top'/></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='Margin' Value='0,8,0,0'/></Style>
<Style TargetType='Button'><Setter Property='Foreground' Value='#e6f1f2'/><Setter Property='Background' Value='#16272b'/><Setter Property='BorderBrush' Value='#5b7d83'/><Setter Property='Padding' Value='18,9'/><Setter Property='Cursor' Value='Hand'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#2bc4c4'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderThickness' Value='2'/><Setter TargetName='b' Property='BorderBrush' Value='#ffffff'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#5b7d83' CornerRadius='4' Margin='3,0,0,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>");
        }

        // ---- passos
        public void Ir(int n)
        {
            _passo = n; _corpo.Children.Clear(); _topo.Children.Clear(); _grade = null; _pe.Children.Clear(); _nav.Children.Clear(); _principal = null; _dica.Text = "Dica: " + Dicas[n]; _rola.ScrollToTop();
            for (var i = 0; i < Passos.Length; i++) _nav.Children.Add(new TextBlock { Text = (i < n ? "✓  " : i == n ? "›  " : "    ") + Passos[i], Foreground = i == n ? Texto : Apagado, FontWeight = i == n ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 13) });
            new Action[] { BoasVindas, Computador, Pastas, Loja, Verificar, Instalar, Pronto }[n]();
        }
        private void Titulo(string t, string p) { _topo.Children.Add(new TextBlock { Text = t, FontSize = 25, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }); if (p != "") _topo.Children.Add(Par(p, Apagado, 0, 18)); }
        /// <summary>Campos em duas colunas, para o passo inteiro caber sem rolar.</summary>
        private void Colunas() { _grade = new WrapPanel { Margin = new Thickness(0, 0, -20, 0) }; _corpo.Children.Add(_grade); }
        private void Campinho(Label l, Control t, string ajuda)
        {
            var s = new StackPanel { Width = _grade != null ? 296 : 460, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, _grade != null ? 18 : 0, 15) }; s.Children.Add(l); s.Children.Add(t);
            if (ajuda != "") s.Children.Add(new TextBlock { Text = ajuda, Foreground = Apagado, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) }); (_grade ?? _corpo).Children.Add(s);
        }
        private static TextBlock Par(string t, Brush c, double cima = 0, double baixo = 0) { return new TextBlock { Text = t, Foreground = c, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, cima, 0, baixo), LineHeight = 22 }; }
        private Button Bot(string t, Action f, bool principal = false, Dock lado = Dock.Right)
        {
            var b = new Button { Content = t, Margin = lado == Dock.Right ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0), MinWidth = 110 }; AutomationProperties.SetAutomationId(b, t);
            if (principal) { b.Background = Marca; b.BorderBrush = Marca; b.Foreground = Escuro; b.FontWeight = FontWeights.SemiBold; b.IsDefault = true; _principal = b; }
            b.Click += (s, a) => f(); DockPanel.SetDock(b, lado); _pe.Children.Add(b); return b;
        }
        private TextBox Entrada(string rotulo, string valor, Action<string> muda, string ajuda = "", int max = 80, bool foco = false)
        {
            var l = new Label { Content = rotulo, Foreground = Texto, Padding = new Thickness(0, 0, 0, 4) }; var t = new TextBox { Text = valor, MaxLength = max }; AutomationProperties.SetAutomationId(t, rotulo); AutomationProperties.SetName(t, rotulo);
            l.Target = t; t.TextChanged += (s, a) => muda(t.Text); Campinho(l, t, ajuda);
            if (foco) t.Loaded += (s, a) => { t.Focus(); t.CaretIndex = t.Text.Length; };
            return t;
        }
        private static readonly string[] Ufs = "AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".Split(' ');
        /// <summary>Estado escolhido numa lista (nada de digitar a sigla).</summary>
        private ComboBox ListaUf(string rotulo, string valor, Action<string> muda, string ajuda)
        {
            var l = new Label { Content = rotulo, Foreground = Texto, Padding = new Thickness(0, 0, 0, 4) }; var c = new ComboBox { ItemsSource = Ufs, SelectedItem = Ufs.Contains(valor) ? valor : null }; AutomationProperties.SetAutomationId(c, rotulo); AutomationProperties.SetName(c, rotulo);
            l.Target = c; c.SelectionChanged += (s, a) => muda(c.SelectedItem as string ?? ""); Campinho(l, c, ajuda); return c;
        }
        /// <summary>CNPJ com 14 numeros: busca nome e estado na base publica (mesma do cadastro de clientes). Sem internet, nada muda.</summary>
        private int _consulta; private string _consultado = ""; private Func<bool> LojaIncompleta = () => false;
        private void BuscarCnpj(string cnpj, TextBox nome, ComboBox uf)
        {
            var d = new string((cnpj ?? "").Where(char.IsDigit).ToArray()); if (d.Length != 14 || _e.Teste || d == _consultado) return; _consultado = d; var n = ++_consulta;
            _dica.Text = "Buscando o nome e o estado da loja pelo CNPJ...";
            Task.Run(() => { try { int s; var r = Rede.Pedir("https://brasilapi.com.br/api/cnpj/v1/" + d, "GET", null, null, null, out s, 8000); return s == 200 ? r : null; } catch (Exception) { return null; } }).ContinueWith(t =>
            {
                if (n != _consulta) return; var r = t.Result;
                if (r == null) { _consultado = ""; _dica.Text = "Não foi possível buscar os dados pelo CNPJ. Preencha o nome e escolha o estado."; return; }
                var fantasia = r.Texto("nome_fantasia").Trim(); var razao = r.Texto("razao_social").Trim(); var sigla = r.Texto("uf").Trim().ToUpperInvariant();
                if (nome != null && nome.Text.Trim() == "") nome.Text = (fantasia != "" ? fantasia : razao).Length > 40 ? (fantasia != "" ? fantasia : razao).Substring(0, 40) : (fantasia != "" ? fantasia : razao);
                if (uf != null && Ufs.Contains(sigla)) uf.SelectedItem = sigla;
                _dica.Text = razao == "" ? "" : "Encontrado: " + razao + (sigla == "" ? "" : " (" + sigla + ")") + ". Confira os dados.";
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        private PasswordBox Senha(string rotulo, Action<string> muda, string valor)
        {
            var l = new Label { Content = rotulo, Foreground = Texto, Padding = new Thickness(0, 0, 0, 4) }; var t = new PasswordBox { Password = valor, MaxLength = 10 }; AutomationProperties.SetAutomationId(t, rotulo); AutomationProperties.SetName(t, rotulo);
            l.Target = t; t.PasswordChanged += (s, a) => muda(t.Password); Campinho(l, t, "");
            return t;
        }
        /// <summary>Mascara 00.000.000/0000-00 ao digitar e ao colar (com ou sem pontuacao).</summary>
        private static void MascaraCnpj(TextBox t)
        {
            var mudando = false;
            t.TextChanged += (s, a) =>
            {
                if (mudando) return; var d = new string(t.Text.Where(char.IsDigit).ToArray()); if (d.Length > 14) d = d.Substring(0, 14);
                var m = new StringBuilder(); for (var i = 0; i < d.Length; i++) { if (i == 2 || i == 5) m.Append('.'); else if (i == 8) m.Append('/'); else if (i == 12) m.Append('-'); m.Append(d[i]); }
                if (m.ToString() == t.Text) return; mudando = true; t.Text = m.ToString(); t.CaretIndex = t.Text.Length; mudando = false;
            };
        }
        /// <summary>Confere os campos antes de sair da tela: aponta o primeiro que falta e nao avanca.</summary>
        private bool Falta(Control campo, string aviso) { _dica.Text = aviso; campo.Focus(); if (campo is TextBox t) t.SelectAll(); return true; }

        private void BoasVindas()
        {
            Titulo("Bem-vindo ao NetControlPlus", "Vamos instalar o programa neste computador. Leva poucos minutos, e os dados que já existirem na loja são mantidos.");
            _corpo.Children.Add(Par("Tenha em mãos:", Texto, 0, 6));
            foreach (var t in new[] { "o CNPJ da loja;", "a chave de ativação, que está no painel;", "nos caixas, o código que aparece no servidor ao terminar a instalação." }) _corpo.Children.Add(Par("•  " + t, Apagado, 0, 4));
            Bot("Começar", () => Ir(1), true);
        }
        private void Computador()
        {
            Titulo("Como este computador vai ser usado?", "Cada loja tem um servidor, que guarda os dados. Os outros computadores se ligam a ele pela rede.");
            foreach (var srv in new[] { true, false })
            {
                var s = new StackPanel { Margin = new Thickness(8, -3, 0, 0) }; s.Children.Add(new TextBlock { Text = srv ? "Servidor da loja" : "Caixa ou balcão", FontWeight = FontWeights.SemiBold }); s.Children.Add(new TextBlock { Text = srv ? "Guarda os dados, faz a cópia de segurança e também pode vender." : "Usa os dados do servidor. Precisa estar na mesma rede.", Foreground = Apagado, TextWrapping = TextWrapping.Wrap });
                var r = new RadioButton { Content = s, IsChecked = _e.Servidor == srv, GroupName = "t" }; AutomationProperties.SetAutomationId(r, srv ? "servidor" : "caixa"); AutomationProperties.SetName(r, srv ? "Servidor da loja" : "Caixa ou balcão"); r.Checked += (o, a) => _e.Servidor = srv; _corpo.Children.Add(r);
            }
            Bot("Avançar", () => Ir(2), true); Bot("Voltar", () => Ir(0));
        }
        private void Pastas()
        {
            Titulo("Onde instalar", _e.Servidor ? "Pode deixar como está. Se houver um segundo disco, guarde nele as cópias de segurança." : "Pode deixar como está.");
            var junto = _e.Copias == Path.Combine(_e.Pasta, "Copias");
            Entrada("Programa", _e.Pasta, v => { _e.Pasta = v.Trim().TrimEnd('\\'); if (junto) _e.Copias = Path.Combine(_e.Pasta, "Copias"); }, "", 80, true);
            if (_e.Servidor) Entrada("Cópias de segurança", _e.Copias, v => { junto = false; _e.Copias = v.Trim().TrimEnd('\\'); }, "São 7 cópias, uma para cada dia da semana.");
            var c = new CheckBox { Content = "Criar atalho na área de trabalho", IsChecked = _e.Atalho }; c.Click += (s, a) => _e.Atalho = c.IsChecked == true; _corpo.Children.Add(c);
            Bot("Avançar", () => Ir(3), true); Bot("Voltar", () => Ir(1));
        }
        private void Loja()
        {
            if (_e.Servidor)
            {
                var ja = File.Exists(Path.Combine(_e.Pasta, "config", "loja.json"));
                Titulo("Dados da loja e ativação", ja ? "Esta loja já está instalada aqui. Os dados, usuários e senhas serão mantidos." : "Crie também o primeiro usuário, que será o administrador da loja.");
                Colunas(); TextBox nomeLoja = null, usuario = null; ComboBox ufLoja = null; PasswordBox senha = null; var cnpj = Entrada("CNPJ", _e.Cnpj, v => _e.Cnpj = v, ja ? "" : "O nome e o estado são buscados pelo CNPJ.", 18, true); MascaraCnpj(cnpj); cnpj.MaxLength = 40;
                if (!ja) { nomeLoja = Entrada("Nome da loja", _e.Nome, v => _e.Nome = v, "", 40); ufLoja = ListaUf("Estado", _e.Uf, v => _e.Uf = v, ""); cnpj.TextChanged += (s, a) => BuscarCnpj(cnpj.Text, nomeLoja, ufLoja); usuario = Entrada("Usuário administrador", _e.Usuario, v => _e.Usuario = v, "De 3 a 10 letras ou números.", 10); senha = Senha("Senha (de 6 a 10 letras ou números)", v => _e.Senha = v, _e.Senha); }
                LojaIncompleta = () =>
                {
                    var d = new string((_e.Cnpj ?? "").Where(char.IsDigit).ToArray());
                    if (!Motor.CnpjCerto(d)) return Falta(cnpj, d.Length < 14 ? "Falta o CNPJ: são 14 números." : "O CNPJ não confere. Confira os números.");
                    if (ja) return false;
                    if ((_e.Nome ?? "").Trim().Length < 3) return Falta(nomeLoja, "Falta o nome da loja.");
                    if (!Ufs.Contains(_e.Uf ?? "")) return Falta(ufLoja, "Escolha o estado da loja na lista.");
                    if (!System.Text.RegularExpressions.Regex.IsMatch((_e.Usuario ?? "").Trim(), "^[A-Za-z0-9]{3,10}$") || _e.Usuario.Trim().Equals("SUPORTE", StringComparison.OrdinalIgnoreCase)) return Falta(usuario, "O usuário administrador precisa ter de 3 a 10 letras ou números.");
                    var sn = (_e.Senha ?? "").ToUpperInvariant().Trim(); if (sn.Length < 6 || sn.Length > 10 || sn.Distinct().Count() < 3 || sn == _e.Usuario.Trim().ToUpperInvariant()) return Falta(senha, "A senha precisa ter de 6 a 10 letras ou números e não pode ser fácil.");
                    return false;
                };
                Entrada("Chave de ativação", _e.Chave, v => _e.Chave = v.Trim(), ja ? "Deixe em branco se este computador já está ativado." : "Vale para um computador. Sem a chave, dá para ativar depois.", 40);
            }
            else
            {
                Titulo("Ligar ao servidor da loja", "O código aparece no servidor quando a instalação dele termina.");
                Colunas(); Entrada("Código do servidor", _e.CodigoCaixa, v => _e.CodigoCaixa = v, "São 16 letras e números. O servidor é procurado sozinho na rede.", 24, true); Entrada("Nome do servidor (se souber)", _e.EnderecoServidor, v => _e.EnderecoServidor = v);
                Entrada("Chave de ativação deste computador", _e.Chave, v => _e.Chave = v.Trim(), "Sem a chave, dá para ativar depois.", 40); Entrada("Usuário do programa", _e.Usuario, v => _e.Usuario = v, "Só é preciso para ativar agora.", 10); Senha("Senha", v => _e.Senha = v, _e.Senha);
            }
            Bot("Avançar", () => { if (!_e.Servidor || !LojaIncompleta()) Ir(4); }, true); Bot("Voltar", () => Ir(2));
        }

        // ---- verificacao e instalacao
        private async void Verificar()
        {
            Titulo("Verificando tudo", "Nada é instalado enquanto houver um erro."); _lista = new StackPanel(); _corpo.Children.Add(_lista); var b = Bot("Instalar", () => Ir(5), true); b.IsEnabled = false; var v = Bot("Voltar", () => Ir(3)); v.IsEnabled = false; _ocupado = true;
            var ok = true;
            try
            {
                if (_m != null) _m.Dispose(); _m = new Motor(_e, _exe); _m.Mudou = Mostrar; _itens = _m.Verificacoes(); Mostrar();
                await Task.Run(() => { foreach (var i in _itens) ok &= _m.Rodar(i); });
            }
            catch (Problema p) { ok = false; _lista.Children.Clear(); _lista.Children.Add(Par(p.Message + " " + p.Fazer, Vermelho)); }
            _ocupado = false; v.IsEnabled = true; var t = (TextBlock)_topo.Children[0]; var erros = _itens == null ? 1 : _itens.Count(i => i.Estado == Estado.Erro);
            if (ok) { t.Text = "Tudo verificado"; b.IsEnabled = true; b.Focus(); return; }
            t.Text = erros == 1 ? "Falta corrigir 1 item" : "Falta corrigir " + erros + " itens"; _pe.Children.Clear(); Bot("Verificar de novo", () => Ir(4), true).Focus(); Bot("Voltar", () => Ir(3)); BotaoRelatorio();
        }
        private void BotaoRelatorio() { Bot("Salvar relatório", SalvarRelatorio, false, Dock.Left); }
        private void SalvarRelatorio()
        {
            if (_m == null) return; var arq = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NetControlPlus-relatorio.txt"); if (_e.Teste) arq = Path.Combine(_e.Pasta, "relatorio.txt");
            _m.R.Gravar(arq); _dica.Text = "Relatório salvo em " + arq + ". Mande esse arquivo ao suporte: ele não tem senhas nem chaves.";
        }
        private async void Instalar()
        {
            Titulo("Instalando e testando", "Cada parte é testada depois de instalada."); _barra = new ProgressBar { Height = 8, Margin = new Thickness(0, 0, 0, 16), Background = Campo, Foreground = Marca, BorderThickness = new Thickness(0) }; AutomationProperties.SetName(_barra, "Andamento"); _corpo.Children.Add(_barra); _lista = new StackPanel(); _corpo.Children.Add(_lista);
            _ocupado = true; _itens = _m.Etapas(); Mostrar(); Item falhou = null; string inesperado = null;
            await Task.Run(() => { try { falhou = _m.Instalar(_itens); } catch (Exception x) { _m.R.Linha(x.ToString()); inesperado = x.Message; } }); _ocupado = false;
            if (falhou == null && inesperado == null) { Ir(6); return; }
            ((TextBlock)_topo.Children[0]).Text = "A instalação não terminou"; ((TextBlock)_topo.Children[1]).Text = inesperado == null ? "Parou em \"" + falhou.Nome + "\". Tudo voltou como estava antes." : "Aconteceu algo inesperado. Salve o relatório e fale com o suporte.";
            Bot("Tentar de novo", () => Ir(4), true).Focus(); Bot("Voltar", () => Ir(3)); BotaoRelatorio();
        }
        private int _pedido;
        private void Mostrar() { if (Interlocked.Exchange(ref _pedido, 1) == 0) Dispatcher.BeginInvoke(new Action(() => { _pedido = 0; Desenhar(); })); }
        private void Desenhar()
        {
            if (_itens == null || _lista == null) return; _lista.Children.Clear(); FrameworkElement atual = null;
            foreach (var i in _itens)
            {
                var g = new Grid { Margin = new Thickness(0, 0, 0, 10) }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); var s = new StackPanel(); s.Children.Add(new TextBlock { Text = i.Nome, Foreground = i.Estado == Estado.Espera ? Apagado : Texto, TextWrapping = TextWrapping.Wrap });
                if (i.Detalhe != "") s.Children.Add(new TextBlock { Text = i.Detalhe, FontSize = 13.5, Foreground = i.Estado == Estado.Erro ? Vermelho : Apagado, TextWrapping = TextWrapping.Wrap }); if (i.Fazer != "") s.Children.Add(new TextBlock { Text = i.Fazer, FontSize = 13.5, Foreground = Texto, TextWrapping = TextWrapping.Wrap });
                var e = new TextBlock { Margin = new Thickness(16, 0, 4, 0), Text = i.Estado == Estado.Ok ? "✓ OK" : i.Estado == Estado.Resolvido ? "✓ resolvido" : i.Estado == Estado.Aviso ? "! atenção" : i.Estado == Estado.Erro ? "✕ erro" : i.Estado == Estado.Fazendo ? (i.Andamento > 0 ? i.Andamento + "%" : "…") : "", Foreground = i.Estado == Estado.Erro ? Vermelho : i.Estado == Estado.Aviso ? Amarelo : i.Estado == Estado.Fazendo ? Marca : Verde };
                Grid.SetColumn(e, 1); g.Children.Add(s); g.Children.Add(e); _lista.Children.Add(g); if (i.Estado == Estado.Fazendo || i.Estado == Estado.Erro && atual == null) atual = g;
            }
            if (atual != null) atual.BringIntoView();
            if (_barra != null && _passo == 5) _barra.Value = _itens.Sum(i => i.Estado == Estado.Espera ? 0 : i.Estado == Estado.Fazendo ? i.Andamento / 100.0 : 1) * 100 / _itens.Count;
        }
        private void Pronto()
        {
            Titulo("Tudo pronto", _m.AvisoFinal == "" ? "O NetControlPlus foi instalado, todos os testes passaram e este computador está ativado." : "O NetControlPlus foi instalado e testado."); if (_m.AvisoFinal != "") _corpo.Children.Add(Par(_m.AvisoFinal, Amarelo, 0, 14));
            if (_e.Servidor)
            {
                _corpo.Children.Add(Par("Código para ligar os caixas a este servidor:", Texto, 0, 6)); var t = new TextBox { Text = _m.CodigoDosCaixas, IsReadOnly = true, FontSize = 24, FontFamily = new FontFamily("Consolas"), HorizontalAlignment = HorizontalAlignment.Left }; AutomationProperties.SetAutomationId(t, "codigo"); AutomationProperties.SetName(t, "Código dos caixas"); _corpo.Children.Add(t);
                _corpo.Children.Add(Par("Nome deste servidor: " + Environment.MachineName + ". O código também ficou em " + Path.Combine(_e.Pasta, "config") + ".", Apagado, 8, 14)); _corpo.Children.Add(Par("A cópia de segurança é feita todo dia, a partir das 19h, em " + _e.Copias + ".", Apagado, 0, 8));
                _corpo.Children.Add(Par("O funcionário 01 fecha as vendas e começa com a mesma senha do administrador.", Apagado));
            }
            var c = new CheckBox { Content = "Abrir o NetControlPlus agora", IsChecked = !_e.Teste, Margin = new Thickness(0, 18, 0, 0) }; _corpo.Children.Add(c);
            // pelo Explorer: assim o programa abre com a permissao comum da pessoa, e nao como administrador
            Bot("Concluir", () => { if (c.IsChecked == true) Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + Path.Combine(_e.Pasta, "programa", "NetControlPlus.exe") + "\""); Close(); }, true).Focus();
        }
    }

    public static class Programa
    {
        [STAThread]
        public static int Main(string[] a)
        {
            var exe = Assembly.GetExecutingAssembly().Location;
            AppDomain.CurrentDomain.UnhandledException += (s, x) => { try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "NetControlPlus-instalador-erro.txt"), x.ExceptionObject.ToString()); } catch (IOException) { } };
            if (a.Length > 0 && a[0] == "/desinstalar")
            {
                var raiz = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe), ".."));
                if (!File.Exists(Path.Combine(raiz, "instalacao.json"))) { MessageBox.Show("Esta não é uma instalação do NetControlPlus.", "NetControlPlus"); return 1; }
                if (Process.GetProcessesByName("NetControlPlus").Length > 0) { MessageBox.Show("Feche o NetControlPlus e tente de novo.", "NetControlPlus"); return 1; }
                if (MessageBox.Show("Remover o NetControlPlus deste computador?\n\nOs dados da loja e as cópias de segurança serão mantidos.", "NetControlPlus", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return 0;
                try { MessageBox.Show(Motor.Desinstalar(raiz), "NetControlPlus"); return 0; } catch (Exception x) { MessageBox.Show("Não foi possível remover tudo: " + x.Message, "NetControlPlus"); return 1; }
            }
            var e = new Escolhas();
#if TESTE
            // laboratorio: escolhas em JSON; "/silencioso" roda sem janela e responde em JSON no arquivo indicado
            if (a.Length >= 2 && a[0] == "/teste") { e = Json.Ler<Escolhas>(File.ReadAllText(a[1])); e.Teste = true; }
            if (a.Length >= 4 && a[2] == "/silencioso")
            {
                var m = new Motor(e, exe); var vs = m.Verificacoes(); var ok = true; foreach (var i in vs) ok &= m.Rodar(i); Item f = null; var et = new List<Item>(); if (ok) { et = m.Etapas(); f = m.Instalar(et); }
                Func<Item, object> r = i => new { i.Nome, Estado = i.Estado.ToString(), i.Detalhe, i.Fazer };
                File.WriteAllText(a[3], Json.Escrever(new { verificou = ok, instalou = ok && f == null, falhou = f == null ? "" : f.Nome, verificacoes = vs.Select(r), etapas = et.Select(r), codigo = m.CodigoDosCaixas, portaBanco = e.PortaBanco, portaRede = e.PortaRede, aviso = m.AvisoFinal, relatorio = m.R.Texto, maquina = Maquina.Impressao() }), new UTF8Encoding(false));
                if (ok && f == null && a.Length >= 5) while (!File.Exists(a[4])) Thread.Sleep(200);   // mantem o servidor de teste no ar ate o arquivo de parada aparecer
                if (ok && f == null) m.EncerrarTeste();
                return 0;
            }
#endif
            var j = new Janela(e, exe); new Application().Run(j);
#if TESTE
            if (e.Teste && j.Motor != null) j.Motor.EncerrarTeste();
#endif
            return 0;
        }
    }
}
