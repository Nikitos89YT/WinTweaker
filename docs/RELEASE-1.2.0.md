# WinTweaker 1.2.0

## Русский

Диспетчер процессов теперь можно вынести в отдельное окно, а поддерживаемые локальные ограничения Windows — снять по одному или одной операцией с общим снимком восстановления.

### Что изменилось

- **Первый этап.** Появились поиск по функциям, настройки Проводника и персонализации, просмотр процессов, служб и пакетов, управление питанием и журнал изменений. Центр восстановления показывает исходное значение и проверяет конфликты перед откатом.
- **Второй этап.** Добавлены русская и английская локализации интерфейса, настройка разделов, системный трей, таймер выключения с отменой и дополнительные параметры питания. Расширены диагностика оборудования, отчёт о ПК, просмотр ассоциаций, заданий и компонентов Windows.
- **Производительность.** Окна диспетчера разделяют один опрос. Обновляются изменившиеся строки, сохраняются выбор и сортировка. Мониторинг читает память без ежесекундного WMI-запроса и получает показатели GPU одним снимком. В коротком локальном сравнении нагрузка CPU при работе диспетчера с оверлеем снизилась с 4,97% до 3,22%. Результат зависит от компьютера и нагрузки.
- **Unlocker.** Из 30 карточек 18 поддерживают снятие известных ограничений HKCU, включая запрет диспетчера задач. «Разблокировать всё» показывает список, включая скрытые фильтрами пункты. Подтвердите источник и свои полномочия. После выполнения проверьте отчёт и при необходимости отмените операцию в центре восстановления.

### Установка и ограничения

Windows 10/11 x64. Выберите меньший архив WinTweaker-1.2.0-win-x64.zip, если установлен .NET Desktop Runtime 10 x64. В WinTweaker-1.2.0-win-x64-self-contained.zip среда уже есть. Распакуйте архив целиком и запустите WinTweaker.exe. Функции одинаковы.

Часть операций требует прав администратора. Машинные и управляемые политики, неизвестные значения и неоднозначные правила запуска остаются диагностическими. Удаление значения не гарантирует доступ, если действуют другие правила. Не все действия обратимы. Возможности FPS зависят от игры и прав PresentMon.

Реальные изменения политик и их откат, выключение по таймеру, запись схем питания, установка компонентов и системное восстановление ещё требуют проверки в изолированной Windows. Симуляции этих операций не подтверждают их работу на вашем ПК.

---

## English

You can now open the process manager in a separate window and remove supported local Windows restrictions individually or as a group with one recovery snapshot.

### What's new

- **First stage.** Feature search, Explorer and personalization settings, process, service and package views, power controls and change history. Recovery Center shows previous values and checks for conflicts before rollback.
- **Second stage.** Russian and English UI localization, customizable navigation, system tray support, a cancellable shutdown timer and more power settings. Expanded hardware diagnostics, PC reports, file association, scheduled task and Windows component views.
- **Performance.** Process windows share one polling cycle. The table updates changed rows and retains selection and sorting. Monitoring reads memory without polling WMI every second and samples GPU counters together. In a short local comparison, CPU use with the process manager and overlay fell from 4.97% to 3.22%. Results vary by device and workload.
- **Unlocker.** Of 30 diagnostic cards, 18 support removing known current-user restrictions, including Task Manager restrictions. Unlock all lists eligible changes, including items hidden by filters. Confirm their origin and your authority to change them. Review the result and use Recovery Center to undo the group if needed.

### Installation and limitations

Windows 10/11 x64. Choose the smaller WinTweaker-1.2.0-win-x64.zip if .NET Desktop Runtime 10 x64 is installed. WinTweaker-1.2.0-win-x64-self-contained.zip includes the runtime. Extract the entire archive and run WinTweaker.exe. Both editions provide the same features.

Some operations require administrator rights. Machine-wide and managed policies, unknown values and ambiguous launch rules remain read-only. Other rules may still block access after removal. Some operations cannot be undone. FPS monitoring depends on the game and PresentMon permissions.

Policy changes and rollback, timed shutdown, power plan writes, component installation and system recovery still require validation in an isolated Windows environment. Simulations do not establish compatibility with your PC.
