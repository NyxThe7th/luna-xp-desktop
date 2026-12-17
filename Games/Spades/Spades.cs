// Spades - an original four-player Spades game for the Windows XP desktop.
// You (South) + North vs West + East. Bid, follow suit, spades are trump, first team to 500 wins.
// Build (C# 5 / .NET 4):  csc /target:winexe /out:Spades.exe /win32icon:Spades.ico Spades.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WindowsXP.Games
{
    enum Suit { Clubs = 0, Diamonds = 1, Hearts = 2, Spades = 3 }

    sealed class Card
    {
        public readonly Suit Suit; public readonly int Rank; // 2..14 (14 = Ace)
        public Card(Suit s, int r) { Suit = s; Rank = r; }
        public bool Red { get { return Suit == Suit.Diamonds || Suit == Suit.Hearts; } }
        public string RankText { get { return Rank <= 10 ? Rank.ToString() : "JQKA".Substring(Rank - 11, 1); } }
        public string SuitText { get { return "\u2663\u2666\u2665\u2660".Substring((int)Suit, 1); } }
        public override string ToString() { return RankText + SuitText; }
    }

    sealed class Player
    {
        public string Name; public List<Card> Hand = new List<Card>();
        public int Bid = -1; public int Tricks; public bool Human;
        public Player(string n, bool h) { Name = n; Human = h; }
        public bool Nil { get { return Bid == 0; } }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.ThreadException += (s, e) => { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spades-error.log"), DateTime.Now + " " + e.Exception + "\r\n"); };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var args = Environment.GetCommandLineArgs();
            Application.Run(new SpadesForm(args.Contains("--selftest")));
        }
    }

    sealed class SpadesForm : Form
    {
        // ---- game state ----
        readonly Random rng = new Random();
        readonly Player[] players = { new Player("You", true), new Player("West", false), new Player("North", false), new Player("East", false) };
        readonly int[] score = new int[2], bags = new int[2];   // team 0 = You+North, team 1 = West+East
        readonly Card[] trick = new Card[4];
        int leader, turn, dealer = 3, handNo, trickCount;
        bool spadesBroken, bidding, gameOver, collecting;
        string status = "";
        const int WinScore = 500, LoseScore = -200;

        // ---- ui ----
        readonly Timer aiTimer = new Timer(), collectTimer = new Timer();
        readonly Panel bidPanel = new Panel();
        readonly Label bidLabel = new Label();
        readonly List<Rectangle> handRects = new List<Rectangle>();
        int hover = -1;
        Image felt, back, icon;
        static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string ArtDir = Path.Combine(Dir, "Art");

        readonly bool selfTest; int testHands, testGames; readonly List<string> testLog = new List<string>();
        public SpadesForm(bool selfTest)
        {
            Text = "Spades"; ClientSize = new Size(1000, 700); MinimumSize = new Size(900, 660);
            StartPosition = FormStartPosition.CenterScreen; DoubleBuffered = true; KeyPreview = true;
            Font = new Font("Tahoma", 8.25f);
            BackColor = Color.FromArgb(0, 96, 48);
            felt = LoadArt("Spades-Table.png"); back = LoadArt("Card-Back-Spades.png"); icon = LoadArt("Spades-32.png");
            try { var ico = Path.Combine(Dir, "Spades.ico"); if (File.Exists(ico)) Icon = new Icon(ico); } catch { }

            var menu = new MenuStrip { Renderer = new LunaBar(), ForeColor = Color.White };
            var game = new ToolStripMenuItem("&Game");
            game.DropDownItems.Add(new ToolStripMenuItem("&New Game", null, (s, e) => NewGame(), Keys.F2));
            game.DropDownItems.Add(new ToolStripSeparator());
            game.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (s, e) => Close()));
            var help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add(new ToolStripMenuItem("&How to Play", null, (s, e) => ShowRules(), Keys.F1));
            help.DropDownItems.Add(new ToolStripMenuItem("&About Spades", null, (s, e) =>
                MessageBox.Show(this, "Spades\nAn original card game for the Windows XP desktop.\n\nYou and North play against West and East. First team to 500 points wins."
#if GITHUB_BUILD
                + "\n\nMade by NyxThe7th with Claude, Codex and Gemini."
#endif
                , "About Spades", MessageBoxButtons.OK, MessageBoxIcon.Information)));
            menu.Items.Add(game); menu.Items.Add(help);
            foreach (ToolStripMenuItem top in menu.Items) { top.ForeColor = Color.White; foreach (ToolStripItem sub in top.DropDownItems) sub.ForeColor = Color.Black; }
            MainMenuStrip = menu; Controls.Add(menu);

            BuildBidPanel();
            aiTimer.Interval = 650; aiTimer.Tick += (s, e) => { aiTimer.Stop(); AiStep(); };
            collectTimer.Interval = 1100; collectTimer.Tick += (s, e) => { collectTimer.Stop(); CollectTrick(); };
            MouseMove += OnMove; MouseClick += OnClick; Resize += (s, e) => { PlaceBidPanel(); Invalidate(); };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            this.selfTest = selfTest;
            if (selfTest) { players[0].Human = false; aiTimer.Interval = 1; collectTimer.Interval = 1; WindowState = FormWindowState.Minimized; ShowInTaskbar = false; }
            NewGame();
        }

        static Image LoadArt(string name)
        {
            try { var p = Path.Combine(ArtDir, name); if (File.Exists(p)) return Image.FromFile(p); } catch { }
            return null;
        }

        // ================= game flow =================
        void NewGame()
        {
            score[0] = score[1] = bags[0] = bags[1] = 0; handNo = 0; gameOver = false; NewHand();
        }

        void NewHand()
        {
            aiTimer.Stop(); collectTimer.Stop();
            handNo++; dealer = (dealer + 1) % 4; spadesBroken = false; trickCount = 0; collecting = false;
            for (int i = 0; i < 4; i++) trick[i] = null;
            var deck = new List<Card>();
            for (int s = 0; s < 4; s++) for (int r = 2; r <= 14; r++) deck.Add(new Card((Suit)s, r));
            for (int i = deck.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = deck[i]; deck[i] = deck[j]; deck[j] = t; }
            foreach (var p in players) { p.Hand.Clear(); p.Bid = -1; p.Tricks = 0; }
            for (int i = 0; i < 52; i++) players[(dealer + 1 + i) % 4].Hand.Add(deck[i]);
            foreach (var p in players) Sort(p.Hand);
            bidding = true; turn = (dealer + 1) % 4; leader = turn;
            status = "Hand " + handNo + ": bidding starts with " + players[turn].Name + ".";
            Invalidate(); NextBidder();
        }

        static void Sort(List<Card> h)
        {
            int[] order = { 1, 0, 3, 2 }; // display: diamonds, clubs, hearts, spades (alternating colours)
            h.Sort((a, b) => a.Suit != b.Suit ? order[(int)a.Suit].CompareTo(order[(int)b.Suit]) : a.Rank.CompareTo(b.Rank));
        }

        void NextBidder()
        {
            if (players.All(p => p.Bid >= 0))
            {
                bidding = false; bidPanel.Visible = false; turn = (dealer + 1) % 4; leader = turn;
                status = players[turn].Name == "You" ? "Your lead." : players[turn].Name + " leads.";
                Invalidate(); Continue(); return;
            }
            if (players[turn].Human)
            {
                int partner = players[2].Bid;
                bidLabel.Text = "How many books will you take?" + (partner >= 0 ? "   (North bid " + BidText(partner) + ")" : "");
                PlaceBidPanel(); bidPanel.Visible = true; bidPanel.BringToFront(); status = "Your bid."; Invalidate();
            }
            else aiTimer.Start();
        }

        void Continue()
        {
            if (gameOver || bidding || collecting) return;
            if (!players[turn].Human) aiTimer.Start();
            else { status = trick.All(c => c == null) ? "Your lead." : "Your turn."; Invalidate(); }
        }

        void AiStep()
        {
            var p = players[turn];
            if (bidding) { p.Bid = AiBid(p); status = p.Name + " bids " + BidText(p.Bid) + "."; turn = (turn + 1) % 4; Invalidate(); NextBidder(); return; }
            Play(turn, AiPlay(turn));
        }

        void Play(int who, Card c)
        {
            var p = players[who];
            p.Hand.Remove(c); trick[who] = c;
            if (c.Suit == Suit.Spades) spadesBroken = true;
            int played = trick.Count(x => x != null);
            if (played == 4)
            {
                int w = Winner(); collecting = true;
                status = players[w].Name + (w == 0 ? " take" : " takes") + " the book.";
                Invalidate(); collectTimer.Start(); turn = w; return;
            }
            turn = (who + 1) % 4; Invalidate(); Continue();
        }

        int Winner()
        {
            int best = leader; var lead = trick[leader].Suit;
            for (int i = 0; i < 4; i++)
            {
                var c = trick[i]; var b = trick[best];
                bool cTrump = c.Suit == Suit.Spades, bTrump = b.Suit == Suit.Spades;
                if (cTrump && !bTrump) best = i;
                else if (c.Suit == b.Suit && c.Rank > b.Rank) best = i;
                else if (!cTrump && !bTrump && c.Suit == lead && b.Suit != lead) best = i;
            }
            return best;
        }

        void CollectTrick()
        {
            players[turn].Tricks++; trickCount++; collecting = false;
            for (int i = 0; i < 4; i++) trick[i] = null;
            leader = turn;
            if (trickCount == 13) { ScoreHand(); return; }
            Invalidate(); Continue();
        }

        void ScoreHand()
        {
            var lines = new List<string>();
            for (int t = 0; t < 2; t++)
            {
                var a = players[t]; var b = players[t + 2];
                int bid = (a.Nil ? 0 : a.Bid) + (b.Nil ? 0 : b.Bid);
                int took = (a.Nil ? 0 : a.Tricks) + (b.Nil ? 0 : b.Tricks);
                int delta = 0, newBags = 0;
                foreach (var p in new[] { a, b })
                    if (p.Nil) { if (p.Tricks == 0) delta += 100; else { delta -= 100; newBags += p.Tricks; } }
                if (bid > 0) { if (took >= bid) { delta += 10 * bid + (took - bid); newBags += took - bid; } else delta -= 10 * bid; }
                bags[t] += newBags;
                if (bags[t] >= 10) { delta -= 100; bags[t] -= 10; lines.Add((t == 0 ? "Your team" : "West/East") + " reached 10 bags: -100."); }
                score[t] += delta;
                lines.Insert(lines.Count, string.Format("{0}: bid {1}, took {2} -> {3}{4} (total {5}, bags {6})",
                    t == 0 ? "You + North" : "West + East", bid + NilNote(a, b), took, delta >= 0 ? "+" : "", delta, score[t], bags[t]));
            }
            Invalidate();
            if (selfTest && SelfTestHand(lines)) return;
            bool end = score[0] >= WinScore || score[1] >= WinScore || score[0] <= LoseScore || score[1] <= LoseScore;
            if (end && score[0] != score[1])
            {
                gameOver = true;
                bool won = score[0] > score[1];
                status = won ? "You and North win the game!" : "West and East win the game.";
                Invalidate();
                if (MessageBox.Show(this, string.Join("\n", lines) + "\n\n" + status + "\n\nPlay again?", "Game Over",
                    MessageBoxButtons.YesNo, won ? MessageBoxIcon.Information : MessageBoxIcon.Exclamation) == DialogResult.Yes) NewGame();
                return;
            }
            MessageBox.Show(this, string.Join("\n", lines), "Hand " + handNo + " Score", MessageBoxButtons.OK, MessageBoxIcon.Information);
            NewHand();
        }

        bool SelfTestHand(List<string> lines)
        {
            testHands++;
            int total = players.Sum(p => p.Tricks);
            if (total != 13 || players.Any(p => p.Hand.Count != 0)) testLog.Add("BAD hand " + testHands + ": books " + total);
            bool end = score[0] >= WinScore || score[1] >= WinScore || score[0] <= LoseScore || score[1] <= LoseScore;
            if (end && score[0] != score[1]) { testGames++; testLog.Add("game " + testGames + ": " + score[0] + " - " + score[1] + " after hand " + handNo); NewGame(); }
            else NewHand();
            if (testHands >= 60) { testLog.Add("hands " + testHands + ", games " + testGames + ", errors " + testLog.Count(x => x.StartsWith("BAD"))); File.WriteAllLines(Path.Combine(Dir, "selftest.txt"), testLog); aiTimer.Stop(); collectTimer.Stop(); BeginInvoke(new Action(Close)); }
            return true;
        }

        static string NilNote(Player a, Player b)
        {
            var n = new List<string>(); if (a.Nil) n.Add(a.Name + " nil"); if (b.Nil) n.Add(b.Name + " nil");
            return n.Count == 0 ? "" : " (" + string.Join(", ", n) + ")";
        }

        static string BidText(int b) { return b == 0 ? "Nil" : b.ToString(); }

        // ================= rules =================
        List<Card> Legal(int who)
        {
            var h = players[who].Hand;
            bool leading = trick.All(c => c == null);
            if (leading)
            {
                if (spadesBroken || h.All(c => c.Suit == Suit.Spades)) return h.ToList();
                return h.Where(c => c.Suit != Suit.Spades).ToList();
            }
            var lead = trick[leader].Suit;
            var follow = h.Where(c => c.Suit == lead).ToList();
            return follow.Count > 0 ? follow : h.ToList();
        }

        // ================= computer players =================
        int AiBid(Player p)
        {
            double est = 0; var h = p.Hand;
            var spades = h.Where(c => c.Suit == Suit.Spades).ToList();
            foreach (var c in spades) { if (c.Rank == 14) est += 1; else if (c.Rank == 13) est += spades.Count >= 2 ? 0.9 : 0.4; else if (c.Rank == 12) est += spades.Count >= 3 ? 0.7 : 0.2; }
            if (spades.Count > 3) est += (spades.Count - 3) * 0.8;
            foreach (Suit s in new[] { Suit.Clubs, Suit.Diamonds, Suit.Hearts })
            {
                var cs = h.Where(c => c.Suit == s).ToList();
                if (cs.Any(c => c.Rank == 14)) est += cs.Count <= 5 ? 1 : 0.6;
                if (cs.Any(c => c.Rank == 13) && cs.Count >= 2 && cs.Count <= 5) est += 0.6;
                if (cs.Count == 0 && spades.Count >= 2) est += 0.7;
                else if (cs.Count == 1 && spades.Count >= 3) est += 0.4;
            }
            int partnerBid = players[(Array.IndexOf(players, p) + 2) % 4].Bid;
            bool safeNil = est < 0.9 && !spades.Any(c => c.Rank >= 11) && spades.Count <= 3 && partnerBid != 0
                && h.Count(c => c.Rank >= 12) <= 1;
            if (safeNil) return 0;
            return Math.Max(1, (int)Math.Round(est));
        }

        Card AiPlay(int who)
        {
            var p = players[who]; var legal = Legal(who);
            int partner = (who + 2) % 4;
            bool leading = trick.All(c => c == null);
            Func<IEnumerable<Card>, Card> low = cs => cs.OrderBy(c => c.Suit == Suit.Spades ? 1 : 0).ThenBy(c => c.Rank).First();
            Func<IEnumerable<Card>, Card> high = cs => cs.OrderByDescending(c => c.Rank).First();

            if (leading)
            {
                if (p.Nil) return low(legal);
                var aces = legal.Where(c => c.Rank == 14 && c.Suit != Suit.Spades).ToList();
                if (aces.Count > 0) return aces[0];
                var team = players[who].Tricks + players[partner].Tricks;
                int teamBid = (p.Nil ? 0 : p.Bid) + (players[partner].Nil ? 0 : players[partner].Bid);
                var sp = legal.Where(c => c.Suit == Suit.Spades).ToList();
                if (sp.Count > 0 && team < teamBid && sp.Any(c => c.Rank >= 13)) return high(sp);
                var nonSp = legal.Where(c => c.Suit != Suit.Spades).ToList();
                if (nonSp.Count > 0)
                {   // lead low from the shortest side suit, to get void and trump later
                    var g = nonSp.GroupBy(c => c.Suit).OrderBy(x => x.Count()).First();
                    return g.OrderBy(c => c.Rank).First();
                }
                return low(legal);
            }

            int winner = CurrentWinner(); var win = trick[winner];
            Func<Card, bool> beats = c => Beats(c, win);
            if (p.Nil)
            {   // stay under the winner with the highest card that still loses
                var under = legal.Where(c => !beats(c)).ToList();
                return under.Count > 0 ? high(under) : low(legal);
            }
            bool partnerWinning = winner == partner && !players[partner].Nil;
            bool last = trick.Count(c => c != null) == 3;
            if (players[partner].Nil && winner == partner)
            {   // cover a nil partner who is about to take a trick
                var over = legal.Where(beats).ToList();
                if (over.Count > 0) return low(over);
            }
            if (partnerWinning && (last || win.Rank >= 13 || win.Suit == Suit.Spades)) return low(legal);
            var winners = legal.Where(beats).ToList();
            if (winners.Count > 0)
            {
                int ourTricks = players[who].Tricks + players[partner].Tricks;
                int ourBid = (p.Nil ? 0 : p.Bid) + (players[partner].Nil ? 0 : players[partner].Bid);
                bool need = ourTricks < ourBid || winner % 2 != who % 2;
                if (need) return last ? low(winners) : (winners.Any(c => c.Suit == win.Suit) ? high(winners.Where(c => c.Suit == win.Suit)) : low(winners));
            }
            return low(legal);
        }

        int CurrentWinner()
        {
            int best = leader; var lead = trick[leader].Suit;
            for (int i = 0; i < 4; i++)
            {
                var c = trick[i]; if (c == null) continue;
                if (Beats(c, trick[best])) best = i;
            }
            return best;
        }

        bool Beats(Card c, Card b)
        {
            var lead = trick[leader].Suit;
            if (c.Suit == Suit.Spades && b.Suit != Suit.Spades) return true;
            if (c.Suit == b.Suit) return c.Rank > b.Rank;
            if (b.Suit != Suit.Spades && c.Suit == lead && b.Suit != lead) return true;
            return false;
        }

        // ================= input =================
        void OnMove(object s, MouseEventArgs e)
        {
            int h = HitCard(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = h >= 0 && CanPlay(h) ? Cursors.Hand : Cursors.Default;
        }

        void OnClick(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int h = HitCard(e.Location);
            if (h < 0) return;
            if (!CanPlay(h))
            {
                if (players[0].Human && turn == 0 && !bidding && !collecting) { status = WhyNot(players[0].Hand[h]); Invalidate(); System.Media.SystemSounds.Beep.Play(); }
                return;
            }
            hover = -1; Play(0, players[0].Hand[h]);
        }

        bool CanPlay(int idx)
        {
            if (gameOver || bidding || collecting || turn != 0) return false;
            return Legal(0).Contains(players[0].Hand[idx]);
        }

        string WhyNot(Card c)
        {
            if (trick.All(x => x == null) && c.Suit == Suit.Spades) return "Spades haven't been broken yet. Lead another suit.";
            return "You must follow suit (" + trick[leader].Suit + ").";
        }

        int HitCard(Point p)
        {
            for (int i = handRects.Count - 1; i >= 0; i--) if (handRects[i].Contains(p)) return i;
            return -1;
        }

        // ================= bid panel =================
        void BuildBidPanel()
        {
            bidPanel.Size = new Size(470, 132); bidPanel.Visible = false;
            bidPanel.BackColor = Color.FromArgb(236, 233, 216); bidPanel.BorderStyle = BorderStyle.FixedSingle;
            var bg = LoadArt("Bid-Panel.png"); if (bg != null) { bidPanel.BackgroundImage = bg; bidPanel.BackgroundImageLayout = ImageLayout.Stretch; }
            var title = new Label { Text = "Your Bid", Font = new Font("Trebuchet MS", 10f, FontStyle.Bold), ForeColor = Color.White,
                BackColor = Color.FromArgb(0, 84, 227), Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) };
            bidLabel.SetBounds(10, 30, 450, 18); bidLabel.BackColor = Color.Transparent;
            bidPanel.Controls.Add(bidLabel); bidPanel.Controls.Add(title);
            for (int i = 0; i <= 13; i++)
            {
                int bid = i;
                var b = new Button { Text = i == 0 ? "Nil" : i.ToString(), Width = i == 0 ? 52 : 52, Height = 26, FlatStyle = FlatStyle.System };
                b.Left = 10 + (i % 7) * 64; b.Top = 54 + (i / 7) * 34;
                b.Click += (s, e) => { players[0].Bid = bid; bidPanel.Visible = false; status = "You bid " + BidText(bid) + "."; turn = 1; Invalidate(); NextBidder(); };
                bidPanel.Controls.Add(b);
            }
            Controls.Add(bidPanel);
        }

        void PlaceBidPanel()
        {
            bidPanel.Left = (ClientSize.Width - bidPanel.Width) / 2;
            bidPanel.Top = ClientSize.Height / 2 - bidPanel.Height / 2 + 30;
        }

        void ShowRules()
        {
            MessageBox.Show(this,
                "You (South) and North are partners against West and East.\n\n" +
                "Bidding: each player says how many of the 13 books they will take. Nil means you take none.\n\n" +
                "Play: each round of four cards is a book. Follow the suit that was led if you can. Spades are trump and beat every other suit. " +
                "You can't lead spades until a spade has been played (spades broken), unless you hold only spades.\n\n" +
                "Scoring: make your team's bid for 10 points per book bid, plus 1 per extra book (a bag). " +
                "Miss it and lose 10 per book bid. Every 10 bags costs 100 points. Nil is +100 if made, -100 if not.\n\n" +
                "First team to 500 wins. A team that drops to -200 loses.",
                "How to Play Spades", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ================= drawing =================
        const int CW = 71, CH = 96;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int top = MainMenuStrip != null ? MainMenuStrip.Bottom : 0;
            var area = new Rectangle(0, top, ClientSize.Width, ClientSize.Height - top);
            DrawFelt(g, area);

            int cx = area.Left + area.Width / 2, cy = area.Top + area.Height / 2 - 20;
            // opponents' and partner's hands (backs)
            DrawBacks(g, players[2].Hand.Count, cx, area.Top + 40, true);
            DrawBacks(g, players[1].Hand.Count, area.Left + 70, cy, false);
            DrawBacks(g, players[3].Hand.Count, area.Right - 70 - CW, cy, false);

            // seat labels
            Seat(g, players[2], 2, new Point(cx, area.Top + 40 + CH + 22));
            Seat(g, players[1], 1, new Point(area.Left + 70 + CW + 95, cy));
            Seat(g, players[3], 3, new Point(area.Right - 70 - CW - 95, cy));
            Seat(g, players[0], 0, new Point(cx, area.Bottom - CH - 60));

            // trick in the middle
            var pos = new[] { new Point(cx - CW / 2, cy + 18), new Point(cx - CW - 40, cy - CH / 2), new Point(cx - CW / 2, cy - CH - 18), new Point(cx + 40, cy - CH / 2) };
            for (int k = 0; k < 4; k++) { int i = (leader + k) % 4; if (trick[i] != null) DrawCard(g, trick[i], new Rectangle(pos[i], new Size(CW, CH)), false); }

            // your hand
            handRects.Clear();
            var h = players[0].Hand; int n = h.Count;
            if (n > 0)
            {
                int step = Math.Min(CW + 6, (area.Width - 80 - CW) / Math.Max(1, n - 1));
                int width = step * (n - 1) + CW; int x0 = cx - width / 2, y0 = area.Bottom - CH - 22;
                var legal = (!bidding && turn == 0 && !collecting && !gameOver) ? Legal(0) : null;
                for (int i = 0; i < n; i++)
                {
                    bool lift = legal != null && legal.Contains(h[i]) && i == hover;
                    var r = new Rectangle(x0 + i * step, y0 - (lift ? 16 : 0), CW, CH);
                    handRects.Add(new Rectangle(r.X, r.Y, i == n - 1 ? CW : step, CH + (lift ? 16 : 0)));
                    DrawCard(g, h[i], r, legal != null && !legal.Contains(h[i]));
                }
            }

            DrawScore(g, area);
#if GITHUB_BUILD
            using (var wf = new Font("Tahoma", 8f, FontStyle.Italic))
                TextRenderer.DrawText(g, "Made by NyxThe7th with Claude, Codex and Gemini", wf,
                    new Rectangle(area.Left + 10, area.Top + 8, 400, 16), Color.FromArgb(200, 225, 245, 225), TextFormatFlags.Left);
#endif
            // status bar
            var sb = new Rectangle(0, ClientSize.Height - 20, ClientSize.Width, 20);
            LunaBar.Paint(g, sb);
            TextRenderer.DrawText(g, status, new Font("Tahoma", 8.25f, FontStyle.Bold), new Rectangle(8, sb.Top + 2, sb.Width - 16, 17), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        void DrawFelt(Graphics g, Rectangle area)
        {
            if (felt != null) { g.DrawImage(felt, area); return; }
            using (var b = new LinearGradientBrush(area, Color.FromArgb(20, 120, 60), Color.FromArgb(0, 78, 38), 90f)) g.FillRectangle(b, area);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(area.Left - area.Width / 4, area.Top - area.Height / 3, area.Width * 3 / 2, area.Height * 5 / 3);
                using (var pb = new PathGradientBrush(path) { CenterColor = Color.FromArgb(70, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } })
                    g.FillRectangle(pb, area);
            }
        }

        void DrawBacks(Graphics g, int count, int x, int y, bool horizontal)
        {
            if (count == 0) return;
            int step = horizontal ? 16 : 14;
            if (horizontal) { int w = step * (count - 1) + CW; x -= w / 2; }
            else y -= (step * (count - 1) + CH) / 2;
            for (int i = 0; i < count; i++)
                DrawBack(g, horizontal ? new Rectangle(x + i * step, y, CW, CH) : new Rectangle(x, y + i * step, CW, CH));
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }

        void Shadow(Graphics g, Rectangle r)
        {
            using (var p = Round(new RectangleF(r.X + 2.5f, r.Y + 3f, r.Width, r.Height), 6))
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillPath(b, p);
        }

        void DrawBack(Graphics g, Rectangle r)
        {
            Shadow(g, r);
            if (back != null) { using (var clip = Round(r, 6)) { var st = g.Save(); g.SetClip(clip); g.DrawImage(back, r); g.Restore(st); } return; }
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (var p = Round(rf, 6)) { g.FillPath(Brushes.White, p); g.DrawPath(Pens.Gray, p); }
            var inner = RectangleF.Inflate(rf, -4, -4);
            using (var p = Round(inner, 4))
            using (var b = new LinearGradientBrush(inner, Color.FromArgb(40, 90, 210), Color.FromArgb(10, 30, 110), 60f))
            {
                g.FillPath(b, p);
                var st = g.Save(); g.SetClip(p);
                // a small comet streak, matching the Solitaire back style
                using (var tail = new LinearGradientBrush(new PointF(inner.Left, inner.Bottom), new PointF(inner.Right - 14, inner.Top + 14), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(170, 255, 255, 255)))
                using (var pen = new Pen(tail, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, inner.Left + 6, inner.Bottom - 8, inner.Right - 16, inner.Top + 16);
                g.FillEllipse(Brushes.White, inner.Right - 21, inner.Top + 11, 10, 10);
                using (var dot = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    foreach (var pt in new[] { new PointF(inner.Left + 12, inner.Top + 14), new PointF(inner.Left + 40, inner.Top + 40), new PointF(inner.Left + 20, inner.Bottom - 30), new PointF(inner.Right - 12, inner.Bottom - 14) })
                        g.FillEllipse(dot, pt.X, pt.Y, 2.5f, 2.5f);
                g.Restore(st);
            }
        }

        void DrawCard(Graphics g, Card c, Rectangle r, bool dim)
        {
            Shadow(g, r);
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            using (var p = Round(rf, 6))
            {
                g.FillPath(Brushes.White, p);
                g.DrawPath(Pens.DimGray, p);
            }
            var col = c.Red ? Color.FromArgb(200, 16, 32) : Color.FromArgb(20, 20, 20);
            using (var b = new SolidBrush(col))
            using (var fRank = new Font("Arial", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var fSuit = new Font("Arial", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var fBig = new Font("Arial", c.Rank > 10 ? 34f : 30f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.DrawString(c.RankText, fRank, b, r.X + 3, r.Y + 3);
                g.DrawString(c.SuitText, fSuit, b, r.X + 4, r.Y + 17);
                var st = g.Save();
                g.TranslateTransform(r.Right, r.Bottom); g.RotateTransform(180);
                g.DrawString(c.RankText, fRank, b, 3, 3);
                g.DrawString(c.SuitText, fSuit, b, 4, 17);
                g.Restore(st);
                var center = c.Rank > 10 ? c.RankText + c.SuitText : c.SuitText;
                var sz = g.MeasureString(center, fBig);
                g.DrawString(center, fBig, b, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
            }
            if (dim) using (var p = Round(rf, 6)) using (var b = new SolidBrush(Color.FromArgb(90, 40, 40, 40))) g.FillPath(b, p);
        }

        void Seat(Graphics g, Player p, int idx, Point center)
        {
            string text = p.Name + (p.Bid >= 0 ? "   Bid " + BidText(p.Bid) + "  Books " + p.Tricks : "");
            bool active = turn == idx && !gameOver && !collecting;
            var sz = TextRenderer.MeasureText(text, Font);
            var r = new Rectangle(center.X - sz.Width / 2 - 10, center.Y - 11, sz.Width + 20, 22);
            using (var path = Round(r, 10))
            using (var b = new SolidBrush(active ? Color.FromArgb(230, 49, 106, 197) : Color.FromArgb(150, 0, 0, 0)))
            {
                g.FillPath(b, path);
                if (active) using (var pen = new Pen(Color.FromArgb(255, 255, 220, 80), 1.5f)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, text, Font, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        void DrawScore(Graphics g, Rectangle area)
        {
            var r = new Rectangle(area.Right - 210, area.Top + 10, 198, 92);
            using (var p = Round(r, 6))
            {
                using (var b = new SolidBrush(Color.FromArgb(236, 233, 216))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(0, 60, 116))) g.DrawPath(pen, p);
            }
            var head = new Rectangle(r.X, r.Y, r.Width, 22);
            using (var hp = Round(head, 6))
            using (var hb = new LinearGradientBrush(head, Color.FromArgb(0, 88, 238), Color.FromArgb(0, 64, 200), 90f)) g.FillPath(hb, hp);
            if (icon != null) g.DrawImage(icon, r.X + 5, r.Y + 3, 16, 16);
            using (var f = new Font("Trebuchet MS", 9f, FontStyle.Bold))
                TextRenderer.DrawText(g, "Score  (to " + WinScore + ")", f, new Rectangle(r.X + (icon != null ? 24 : 8), r.Y + 3, r.Width, 16), Color.White, TextFormatFlags.Left);
            string[] rows = {
                string.Format("You + North   {0,5}   bags {1}", score[0], bags[0]),
                string.Format("West + East    {0,5}   bags {1}", score[1], bags[1]),
                "Hand " + handNo + "   Spades " + (spadesBroken ? "broken" : "not broken")
            };
            for (int i = 0; i < rows.Length; i++)
                TextRenderer.DrawText(g, rows[i], Font, new Point(r.X + 8, r.Y + 28 + i * 20), i == 2 ? Color.FromArgb(80, 80, 80) : Color.Black);
        }
    }
    // XP Luna taskbar look for the menu bar and status bar.
    class LunaBar : ToolStripProfessionalRenderer
    {
        public static void Paint(Graphics g, Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.Empty, Color.Empty, 90f))
            {
                var cb = new System.Drawing.Drawing2D.ColorBlend();
                cb.Colors = new[] { Color.FromArgb(0x3C, 0x81, 0xF3), Color.FromArgb(0x24, 0x5E, 0xDC), Color.FromArgb(0x21, 0x59, 0xD6), Color.FromArgb(0x1C, 0x4E, 0xC4), Color.FromArgb(0x16, 0x45, 0xB8) };
                cb.Positions = new[] { 0f, 0.12f, 0.5f, 0.88f, 1f };
                b.InterpolationColors = cb; g.FillRectangle(b, r);
            }
            using (var p = new Pen(Color.FromArgb(0x7A, 0xA8, 0xF5))) g.DrawLine(p, r.Left, r.Top, r.Right, r.Top);
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBackground(e); return; }
            Paint(e.Graphics, new Rectangle(Point.Empty, e.ToolStrip.Size));
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { if (e.ToolStrip is ToolStripDropDown) base.OnRenderToolStripBorder(e); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Owner is MenuStrip && (e.Item.Selected || e.Item.Pressed))
            {
                using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) e.Graphics.FillRectangle(b, 1, 2, e.Item.Width - 2, e.Item.Height - 4);
                return;
            }
            base.OnRenderMenuItemBackground(e);
        }
    }}
