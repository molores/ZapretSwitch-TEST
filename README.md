<div align="center">

<img src="docs/icon.png" width="88" alt="">

# ZapretSwitch

**Discord, YouTube, Instagram, WhatsApp, X и Telegram снова открываются.<br>Один переключатель вместо `.bat`-файлов.**

[![Версия](https://img.shields.io/github/v/release/towalet/ZapretSwitch?label=%D0%B2%D0%B5%D1%80%D1%81%D0%B8%D1%8F&color=4CC27A)](https://github.com/towalet/ZapretSwitch/releases/latest)
[![Скачивания](https://img.shields.io/github/downloads/towalet/ZapretSwitch/total?label=%D1%81%D0%BA%D0%B0%D1%87%D0%B8%D0%B2%D0%B0%D0%BD%D0%B8%D1%8F&color=4CC27A)](https://github.com/towalet/ZapretSwitch/releases)
[![Сборка](https://github.com/towalet/ZapretSwitch/actions/workflows/build.yml/badge.svg)](https://github.com/towalet/ZapretSwitch/actions/workflows/build.yml)
[![Лицензия MIT](https://img.shields.io/badge/%D0%BB%D0%B8%D1%86%D0%B5%D0%BD%D0%B7%D0%B8%D1%8F-MIT-4CC27A)](LICENSE)

### [Скачать для Windows 10 и 11](https://github.com/towalet/ZapretSwitch/releases/latest/download/ZapretSwitch-Setup.exe)

**Русский** · [English](README.en.md)

<img src="docs/demo.ru.gif" width="404" alt="Окно ZapretSwitch: переключатель включается, напротив сервисов появляется «Работает»">

</div>

> [!NOTE]
> **Это ранняя версия.** Автотесты проходят, но у российских провайдеров она ещё почти не испытана. Обход зависит от провайдера: способ, который помогает у одного, может не помочь у другого. Попробовали? [Напишите, что работает у вашего провайдера](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml), это занимает минуту и помогает остальным.

## Что умеет

- **Сама подбирает способ обхода.** Проверяет 24 стратегии [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) и оставляет лучшую для вашего провайдера.
- **Показывает правду.** Напротив каждого сервиса написано, открывается ли он. Файл скачивается целиком, поэтому соединения, которые замирают после 16 КБ, считаются неработающими.
- **Не только Discord и YouTube.** Instagram, Facebook, WhatsApp, X, Telegram и проверка Cloudflare «Подтвердите, что вы человек». Любой другой сайт добавляется в одно поле.
- **Может сменить IP.** Если у вас есть свой сервер, программа проведёт трафик через него. Российские сайты при этом открываются напрямую.
- **Убирает за собой.** При выключении возвращает файл hosts и настройки Windows.

## Два режима

| | Без сервера | Зарубежный IP |
|---|---|---|
| Цена | Бесплатно | Аренда своего сервера, обычно 2–5 € в месяц |
| Какой IP видят сайты | Ваш обычный | IP вашего сервера |
| Сервисы, которые сами не пускают из России | Не откроются | Обычно откроются |
| Банки и Госуслуги | Как обычно | Как обычно, мимо сервера |
| Онлайн-игры | Пинг не меняется | Пинг выше, лучше выключить |
| Настройка | Нажать на переключатель | [Одна команда на сервере](docs/server.md) |

## Установка

1. Удалите старую сборку zapret, если ставили её как службу: `service.bat` → Remove Services. Выключите GoodbyeDPI. Другой VPN на время первого включения тоже выключите, иначе программа не поймёт, какой способ обхода подходит вашему провайдеру.
2. Скачайте и запустите [ZapretSwitch-Setup.exe](https://github.com/towalet/ZapretSwitch/releases/latest/download/ZapretSwitch-Setup.exe).
3. Если появится синее окно «Система Windows защитила ваш компьютер», нажмите «Подробнее» → «Выполнить в любом случае». Оно появляется, потому что у программы нет платной цифровой подписи. [Как проверить файл](#можно-ли-доверять-файлу).
4. Нажмите на переключатель. Первый подбор способа может занять несколько минут.
5. Перезапустите Discord и браузер.

**Telegram:** в строке Telegram нажмите «Подключить» и подтвердите прокси. Это делается один раз.

## Если что-то не открывается

- **Один сайт:** впишите его адрес в поле «Добавить сайт» и обновите страницу.
- **Раньше работало, потом перестало:** Настройки → «Подобрать способ заново».
- **Не открывается много сайтов:** Настройки → «Широкий режим». Он может сломать другие сайты, тогда выключите его.
- **Ничего не помогло:** включите в Windows безопасный DNS и [напишите, какой у вас провайдер](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml).

## Можно ли доверять файлу

Программе нужны права администратора, поэтому вопрос правильный.

- **Весь код открыт.** Установщик собирает GitHub из этого репозитория, а не автор на своём компьютере. Проверить это можно командой:
  ```powershell
  gh attestation verify ZapretSwitch-Setup.exe --repo towalet/ZapretSwitch
  ```
  Контрольная сумма файла лежит рядом с каждым [выпуском](https://github.com/towalet/ZapretSwitch/releases).
- **Никакой слежки.** Программа не собирает данные, у неё нет своих серверов. Она открывает сервисы из списка, чтобы проверить, работают ли они.
- **Что она меняет, пока включена:** загружает драйвер WinDivert, при необходимости дописывает свой блок в файл hosts и включает метки времени TCP. При выключении всё это возвращается обратно.
- **Антивирус может ругаться на WinDivert.** Этот драйвер перехватывает сетевые пакеты, без него обход невозможен. Если контрольная сумма совпала, добавьте в исключения только папку `C:\Program Files\ZapretSwitch`. Не отключайте антивирус целиком.

Скачивайте программу только со страницы [Releases](https://github.com/towalet/ZapretSwitch/releases). Копии в других местах могут быть с вирусом.

## Вопросы

**Это VPN?** В режиме «Без сервера» нет: трафик идёт напрямую, IP не меняется, скорость не падает. В режиме «Зарубежный IP» трафик идёт через ваш собственный сервер.

**Можно ли держать включённым другой VPN?** Да, начиная с версии 1.1.4. То, что идёт через VPN, программа не трогает.

**Можно ли играть?** Античит может не принять WinDivert. Перед такой игрой выключите переключатель и выйдите из программы через значок возле часов.

**Есть ли версия для телефона, macOS или Linux?** Нет, только Windows 10 и 11 (64 бита).

**Как удалить?** Параметры → Приложения → ZapretSwitch → Удалить.

## Собрать самому

Нужны [.NET SDK](https://dotnet.microsoft.com/download), Git и Python 3.12.

```powershell
git clone https://github.com/towalet/ZapretSwitch
cd ZapretSwitch
.\build.ps1
```

Скрипт сам скачает нужные части точных версий и создаст `ZapretSwitch-Setup.exe`. Проверки: `.\tests\run.ps1`.

## Спасибо

ZapretSwitch только собирает вместе чужую большую работу:
[bol-van/zapret2](https://github.com/bol-van/zapret2),
[Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube),
[Flowseal/tg-ws-proxy](https://github.com/Flowseal/tg-ws-proxy),
[XTLS/Xray-core](https://github.com/XTLS/Xray-core),
[WinDivert](https://github.com/basil00/WinDivert).
Поставьте звезду и им.

Код ZapretSwitch распространяется по лицензии [MIT](LICENSE). Лицензии остальных частей: [THIRD-PARTY.md](THIRD-PARTY.md).
