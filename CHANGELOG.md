# WinTweaker 1.2.1 · Stability Update

## Русский

Предварительный выпуск для Windows x64. Рекомендуем автономный архив WinTweaker-1.2.1-win-x64-self-contained.zip. Распакуйте его целиком. Для меньшего архива нужен .NET Desktop Runtime 10 x64.

Пройдено 133 локальные проверки. Владелец проекта подтвердил работу интерфейса. Реальные изменения политик и их откат, выключение по таймеру, запись схем питания, установка компонентов и восстановление Windows ещё не проверены в изолированной VM.

- Исправлена ручная проверка обновлений. Старый тег WinTweaker больше не мешает проверять остальные релизы GitHub.
- При включённом резервном копировании автосохранение оформления и оверлея сохраняет предыдущие настройки. Загрузка профиля учитывает лимит 64 КиБ, как и импорт.
- Чтение истории в том же экземпляре программы больше не мешает замене снимка. Если последнее чтение в Unlocker завершилось ошибкой до попытки записи, программа не предлагает откат этого пункта.
- Исправлено ожидание ответов при опросе сетевых адаптеров и диагностике ограничений. Отменённый опрос процессов не публикует устаревшие данные. Улучшена обработка недоступных процессов при выборе игры.
- Предпросмотр очистки выполняется в фоне. Обход временных каталогов пропускает точки повторной обработки, включая ссылки на другие папки. Ошибки чтения кэша обрабатываются до удаления файлов из списка.

## English

Pre-release for Windows x64. We recommend WinTweaker-1.2.1-win-x64-self-contained.zip. Extract the entire archive. The smaller package requires .NET Desktop Runtime 10 x64.

133 local checks passed. The project owner confirmed the UI works. Actual policy changes and rollback, timed shutdown, power plan writes, component installation and Windows recovery have yet to be tested in an isolated VM.

- Fixed manual update checks. The legacy WinTweaker tag no longer prevents other GitHub releases from being checked.
- With backups enabled, autosaving appearance and overlay changes preserves the previous settings. Profile loading now enforces the same 64 KiB limit as backup import.
- Reading history in the same instance no longer blocks snapshot replacement. Unlocker no longer offers to undo an item if its final read failed before any write was attempted.
- Network adapter queries and restriction diagnostics now respect cancellation and time limits. Cancelled process polls discard late results. The FPS picker handles unavailable processes.
- Cleanup preview runs in the background. Temporary folder scans skip reparse points, including directory junctions. Cache enumeration errors are handled before files from that list are removed.
