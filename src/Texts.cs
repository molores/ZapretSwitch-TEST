namespace ZapretSwitch
{
    /// <summary>All visible text, in Russian and English.</summary>
    public static class T
    {
        public static bool Ru = true;
        static string S(string ru, string en) { return Ru ? ru : en; }

        public static string Off { get { return S("Выключено", "Off"); } }
        public static string On { get { return S("Включено", "On"); } }
        public static string OffHint { get { return S("Нажмите, чтобы открыть заблокированные сайты", "Turn on to open blocked sites"); } }
        public static string OnHint { get { return S("Можно закрыть окно, программа останется в трее", "You can close this window, the app stays in the tray"); } }
        public static string Starting { get { return S("Включаю…", "Turning on…"); } }
        public static string Stopping { get { return S("Выключаю…", "Turning off…"); } }
        public static string Checking { get { return S("Проверяю сайты…", "Checking sites…"); } }
        public static string WaitingNet { get { return S("Жду интернет…", "Waiting for the internet…"); } }
        public static string NoInternet { get { return S("Интернета нет, даже без обхода. Проверьте подключение и VPN. Когда он появится, программа сама включит обход.", "There is no internet, even without the bypass. Check your connection and VPN. When it is back, the app will start the bypass by itself."); } }
        public static string Finding { get { return S("Ищу доступные адреса…", "Looking for reachable addresses…"); } }
        public static string Tuning(int i, int n) { return S("Подбираю способ обхода: ", "Finding what works: ") + i + "/" + n; }
        public static string TuningHint { get { return S("Обычно это быстро, но может занять 2–3 минуты. Пока сайты могут не открываться.", "This is usually quick but can take 2–3 minutes. Sites may not open meanwhile."); } }
        public static string Services { get { return S("Сайты и программы", "Sites and apps"); } }
        public static string Works { get { return S("Работает", "Works"); } }
        public static string Partly { get { return S("Работает частично", "Partly works"); } }
        public static string Fails { get { return S("Не открывается", "Not opening"); } }
        public static string NotChecked { get { return "—"; } }
        public static string TgConnect { get { return S("Подключить", "Connect"); } }
        public static string TgReady { get { return S("Прокси включён", "Proxy is on"); } }
        public static string TgAgain { get { return S("Ещё раз", "Again"); } }
        public static string TgBroken { get { return S("Прокси не запустился", "Proxy did not start"); } }
        public static string TgAsk { get { return S("Откроется Telegram. Нажмите в нём «Подключить» или «Включить прокси».\n\nКогда программа выключена, этот прокси в Telegram тоже не работает.",
                                                     "Telegram will open. Press \"Connect\" or \"Enable proxy\" there.\n\nWhile this app is off, that proxy in Telegram does not work either."); } }
        public static string ChatGptName { get { return S("ChatGPT без VPN", "ChatGPT without VPN"); } }
        public static string ChatGptFinding { get { return S("Проверяю ChatGPT…", "Checking ChatGPT…"); } }
        public static string ChatGptAsk { get { return S("ChatGPT не обслуживает Россию, поэтому программа откроет его через бесплатные зарубежные серверы GeoHide. Это чужой сервис, автор программы им не управляет.\n\n• Владелец GeoHide увидит ваш IP и то, что вы заходите в ChatGPT. Переписку и пароль он не увидит.\n• OpenAI может заблокировать аккаунт за вход из страны, где ChatGPT не работает. С VPN риск такой же.\n• Сервис может работать медленно или закрыться.\n\nПосле включения перезапустите браузер. Включить?",
                                                      "ChatGPT does not serve Russia, so the app will open it through GeoHide's free servers abroad. This is someone else's service, not run by the author of this app.\n\n• GeoHide's owner will see your IP and that you use ChatGPT. They cannot see your chats or password.\n• OpenAI may block an account used from a country it does not serve. A VPN carries the same risk.\n• The service may be slow or close down.\n\nRestart your browser afterwards. Turn it on?"); } }
        public static string WarpName { get { return S("Telegram без прокси", "Telegram without a proxy"); } }
        public static string WarpConnecting { get { return S("Подключаю…", "Connecting…"); } }
        public static string WarpAsk { get { return S("Telegram пойдёт через WARP, бесплатный туннель американской компании Cloudflare. Остальные сайты он не затронет.\n\n• Программа получит для этого компьютера бесплатный ключ WARP. Нажимая «ОК», вы принимаете условия Cloudflare: cloudflare.com/application/terms\n• Cloudflare увидит ваш IP и то, что вы пользуетесь Telegram. Переписку она не увидит.\n• Некоторые провайдеры блокируют WARP. Тогда программа об этом скажет, а прокси продолжит работать.\n\nКогда появится «Работает», выключите прокси в самом Telegram: Настройки → Продвинутые настройки → Тип соединения → Отключить прокси.",
                                                      "Telegram will go through WARP, a free tunnel run by the US company Cloudflare. Other sites are not affected.\n\n• The app will get a free WARP key for this PC. By pressing OK you accept Cloudflare's terms: cloudflare.com/application/terms\n• Cloudflare will see your IP and that you use Telegram. It cannot see your chats.\n• Some providers block WARP. The app will tell you, and the proxy keeps working.\n\nWhen it says \"Works\", turn off the proxy in Telegram itself: Settings → Advanced → Connection type → Disable proxy."); } }
        public static string WarpBlocked { get { return S("Telegram через WARP не открылся. Скорее всего, провайдер блокирует WARP. Пока пользуйтесь в Telegram прокси, а программа будет пробовать снова каждые 10 минут.", "Telegram did not open through WARP. Your provider probably blocks WARP. Use the proxy in Telegram for now. The app will try again every 10 minutes."); } }
        public static string WarpSilent(string exits) { return S("WARP подключился, но Telegram через него не отвечает (узел Cloudflare: " + exits + "). Пока пользуйтесь в Telegram прокси, а программа будет пробовать снова каждые 10 минут.", "WARP connected, but Telegram does not answer through it (Cloudflare site: " + exits + "). Use the proxy in Telegram for now. The app will try again every 10 minutes."); }
        public static string IpNoteWarp { get { return S("Telegram открывается через Cloudflare WARP. Прокси в самом Telegram должен быть выключен.", "Telegram opens through Cloudflare WARP. The proxy in Telegram itself should be off."); } }
        public static string AddSite { get { return S("Добавить сайт", "Add a site"); } }
        public static string Add { get { return S("Добавить", "Add"); } }
        public static string Remove { get { return S("Убрать", "Remove"); } }
        public static string BadSite { get { return S("Введите адрес сайта, например example.com", "Enter a site address, for example example.com"); } }
        public static string Learned(int n) { return S("Программа сама запоминает сайты, которые блокируются. Найдено: ", "The app learns blocked sites by itself. Found so far: ") + n; }
        public static string Retune { get { return S("Подобрать способ заново", "Find a better method"); } }
        public static string Recheck { get { return S("Проверить сайты", "Check sites"); } }
        public static string Settings { get { return S("Настройки", "Settings"); } }
        public static string Autostart { get { return S("Запускать вместе с Windows", "Start with Windows"); } }
        public static string HumanCheck { get { return S("Cloudflare: проверка на робота", "Cloudflare human check"); } }
        public static string Clouds { get { return S("Другие сайты (облачные сети)", "Other sites (cloud networks)"); } }
        public static string CloudsClosed(string names) { return S("Не открываются: ", "Not opening: ") + names; }
        public static string CloudsChecking { get { return S("Проверяю…", "Checking…"); } }
        public static string TikTokOld { get { return S("С российским IP сам TikTok показывает только старые видео. Для новых нужен VPN или режим «Зарубежный IP».", "TikTok itself shows only old videos to Russian IPs. For new ones you need a VPN or the \"Foreign IP\" mode."); } }
        public static string TikTokClosed { get { return S("Обход не помог. Нужен VPN или режим «Зарубежный IP».", "The bypass did not help. You need a VPN or the \"Foreign IP\" mode."); } }
        public static string Wide { get { return S("Широкий режим: больше сайтов, но некоторые могут сломаться", "Wide mode: covers more sites, may break some"); } }
        public static string TgMedia { get { return S("В Telegram не грузятся фото и видео", "Telegram photos and videos do not load"); } }
        public static string Forget { get { return S("Забыть найденные сайты", "Forget learned sites"); } }
        public static string Project { get { return S("Страница проекта", "Project page"); } }
        public static string OpenLog { get { return S("Открыть журнал", "Open log"); } }
        public static string Language { get { return S("English", "Русский"); } }
        public static string IpNote { get { return S("Программа не меняет ваш IP: сайты по-прежнему видят Россию.", "This app does not change your IP: sites still see Russia."); } }
        public static string IpNoteChatGpt { get { return S("Сайты по-прежнему видят Россию. Только ChatGPT открывается через чужие зарубежные серверы GeoHide.", "Sites still see Russia. Only ChatGPT opens through GeoHide's servers abroad."); } }
        public static string IpNoteServer { get { return S("Российские сайты открываются напрямую и видят ваш обычный IP. Перед онлайн-играми переключайтесь на «Без сервера».", "Russian sites open directly and see your usual IP. Switch to \"No server\" before online games."); } }
        public static string ModeFree { get { return S("Без сервера", "No server"); } }
        public static string ModeServer { get { return S("Зарубежный IP", "Foreign IP"); } }
        public static string KeyTitle { get { return S("Вставьте ключ сервера", "Paste the server key"); } }
        public static string KeySave { get { return S("Сохранить", "Save"); } }
        public static string KeyBad { get { return S("Это не похоже на ключ. Скопируйте обе строки целиком.", "This does not look like a key. Copy both lines in full."); } }
        public static string KeyChange { get { return S("Сменить ключ", "Change key"); } }
        public static string Server(string a) { return S("Сервер: ", "Server: ") + a; }
        public static string NeedKey { get { return S("Сначала вставьте ключ сервера", "Paste the server key first"); } }
        public static string Connecting { get { return S("Подключаюсь к серверу…", "Connecting to the server…"); } }
        public static string SpareRoute { get { return S("Пробую запасной способ", "Trying the spare route"); } }
        public static string SeenAs(string s) { return S("Сайты видят: ", "Sites see: ") + s; }
        public static string ServerSilent { get { return S("Сервер не отвечает. Возможно, его адрес заблокировали. Пока можно включить режим «Без сервера».", "The server does not answer. Its address may be blocked. You can use \"No server\" for now."); } }
        public static string ServerStopped { get { return S("Связь с сервером оборвалась, программа выключена. Сайты снова видят ваш обычный IP.", "The server connection stopped and the app is off. Sites see your usual IP again."); } }
        public static string Open { get { return S("Открыть", "Open"); } }
        public static string TurnOn { get { return S("Включить", "Turn on"); } }
        public static string TurnOff { get { return S("Выключить", "Turn off"); } }
        public static string Exit { get { return S("Выход", "Exit"); } }
        public static string OldService { get { return S("Найдена старая версия zapret, установленная как служба. Вместе они работать не будут.\n\nУдалить старую службу?", "An older zapret is installed as a Windows service. The two cannot run together.\n\nRemove the old service?"); } }
        public static string OldServiceKept { get { return S("Сначала нужно удалить старую службу zapret", "The old zapret service must be removed first"); } }
        public static string OtherRunning { get { return S("Закройте другую программу обхода (zapret или GoodbyeDPI) и попробуйте снова", "Close the other bypass program (zapret or GoodbyeDPI) and try again"); } }
        public static string Missing(string f) { return S("Нет файла " + f + ". Скорее всего, его удалил антивирус. Добавьте папку программы в исключения и установите её заново.", "File " + f + " is missing. Your antivirus probably removed it. Exclude the app folder, then install again."); }
        public static string EngineFailed(string m) { return S("Обход не запустился: ", "The bypass did not start: ") + m; }
        public static string NothingWorks { get { return S("Ни один способ не помог. Выключите VPN и проверьте интернет, затем подберите способ заново.", "No method helped. Turn off any VPN, check your internet, then try finding a method again."); } }
        public static string BypassBreaks { get { return S("С обходом интернет на этом компьютере пропадает, а без него работает. Поэтому обход выключен. Выключите VPN и другие программы обхода, затем включите снова.", "With the bypass, the internet stops working on this PC. Without it, it works. So the bypass is switched off. Turn off any VPN and other bypass programs, then switch on again."); } }
        public static string HostsLocked { get { return S("Антивирус не дал изменить файл hosts. Часть сайтов может не открыться.", "Antivirus blocked changes to the hosts file. Some sites may not open."); } }
        public static string AutostartFailed { get { return S("Не удалось изменить автозапуск", "Could not change the autostart setting"); } }
    }
}
