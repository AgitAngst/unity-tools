using System;

namespace UnityTools.SceneOptimization
{
    public static partial class Strings
    {
        static void AddSafety()
        {
            Add("ui.state.saveError", "Could not save {0}. The file on disk was kept; the change was undone in this window.", "Не удалось сохранить {0}. Файл на диске сохранён; изменение в окне отменено.");
            Add("ui.auto.fail.savePoints", "Could not save the analysed viewpoints file {0}. Nothing was applied.", "Не удалось сохранить проанализированные точки обзора {0}. Ничего не применено.");
            Add("ui.state.broken", "A state file could not be read and was kept as {0}. The window works with empty data until it is fixed.", "Файл состояния не читается; его копия сохранена как {0}. Окно работает с пустыми данными, пока файл не исправят.");
            Add("ui.budgets.corrected", "Loaded budgets were corrected: {0}.", "Загруженные бюджеты исправлены: {0}.");
            Add("ui.budgets.unsaved", "Unsaved changes", "Несохранённые изменения");
            Add("ui.budgets.unsaved.note", "Budget edits in this window are not saved yet. Press Save, or they are lost when the editor reloads them from the file.", "Правки бюджетов в этом окне ещё не сохранены. Нажмите «Сохранить», иначе при перезагрузке редактора они пропадут.");
            Add("ui.budgets.saveError", "Could not save budgets: {0}", "Не удалось сохранить бюджеты: {0}");
            Add("ui.cancelled.run", "Run cancelled — the previous result is shown.", "Прогон отменён — показан предыдущий результат.");
            Add("ui.cancelled.estimate", "Estimate cancelled — the previous numbers are shown.", "Оценка отменена — показаны прежние числа.");
            Add("ui.cancelled.recheck", "Re-check cancelled — the list is unchanged.", "Перепроверка отменена — список не изменён.");
            Add("ui.cancelled.none", "Cancelled — nothing was changed.", "Отменено — ничего не изменено.");
            Add("ui.apply.done", "Applied {0} of {1}.", "Применено {0} из {1}.");
            Add("ui.apply.failed", "Did not apply: {0} — {1}", "Не применено: {0} — {1}");
            Add("ui.apply.skipped", "Skipped: {0} — {1}", "Пропущено: {0} — {1}");
            Add("ui.fix.releaseDisabled", "It stays accepted: its check is turned off. Turn it back on in the Budgets tab.", "Она остаётся допустимой: проверка отключена. Включите её обратно на вкладке «Бюджеты».");
            Add("ui.reload.windowClosed", "A confirmation/preview window was closed by a script reload. Nothing was applied.", "Окно подтверждения/предпросмотра закрылось из-за перезагрузки скриптов. Ничего не применено.");
            Add("ui.disabled.csvNoEstimate", "No estimate yet — run Estimate first.", "Оценки ещё нет — сначала выполните «Оценить».");
            Add("ui.disabled.safeZero", "No visible safe fixes in the current filters.", "Нет видимых безопасных исправлений при текущих фильтрах.");
            Add("ui.disabled.exportNoRun", "Run the audit first.", "Сначала выполните аудит.");
            Add("ui.auto.fail.play", "Play Mode: optimization applies in Edit Mode only.", "Режим игры: оптимизация применяется только в режиме редактирования.");
            Add("ui.auto.fail.stale", "Stale plan: the saved scenes, budgets or viewpoints changed since the analysis. Run the analysis again.", "План устарел: сохранённые сцены, бюджеты или точки изменились с момента анализа. Запустите анализ снова.");
            Add("ui.auto.fail.dirtyScene", "Unsaved changes in the scene “{0}”: save or discard them, then try again.", "Несохранённые изменения в сцене «{0}»: сохраните или отмените их и повторите.");
            Add("ui.auto.fail.dirty", "Unsaved or untitled scenes: save every scene before applying.", "Несохранённые или безымянные сцены: сохраните все сцены перед применением.");
            Add("ui.auto.fail.lighting", "Lighting changes require their own confirmation in the preview.", "Изменения освещения требуют отдельного подтверждения в предпросмотре.");
            Add("ui.auto.fail.rollbackDirty", "Unsaved changes in an affected scene (original or copy): save or discard them before rolling back.", "Несохранённые изменения в затронутой сцене (исходной или копии): сохраните или отмените их перед откатом.");
            Add("ui.auto.fail.deleteRefused", "Refusing to delete {0}: it is not verified as this session's untouched failed copy. Delete it manually in the Project window if you mean to discard it.", "Отказ удалять {0}: это не проверенная неудавшаяся копия этой сессии в неизменном виде. Удалите вручную в окне Project, если хотите от неё избавиться.");
            Add("ui.auto.deleteFailed.ask", "Delete the failed copy folder {0}? Only the verified failed copy is removed.", "Удалить неудавшуюся папку копии {0}? Будет удалена только проверенная неудавшаяся копия.");
            Add("ui.auto.failedDeleted", "Failed copy deleted: {0}", "Неудавшаяся копия удалена: {0}");
            Add("ui.scope.dirtyScene", "Unsaved changes in the scene \u201c{0}\u201d: save or discard them before opening another scene.", "Несохранённые изменения в сцене \u00ab{0}\u00bb: сохраните или отмените их, прежде чем открывать другую сцену.");
            Add("ui.auto.fail.deleteCopy", "Could not delete the optimization copy {0}; delete it manually under Assets/SceneAuditOptimized.", "Не удалось удалить копию оптимизации {0}; удалите её вручную в Assets/SceneAuditOptimized.");
            Add("ui.auto.fail.createCopy", "Creating the optimization copy failed: {0}", "Создание копии оптимизации не удалось: {0}");
            Add("ui.auto.failedFolder", "The failed copy was left at {0}.", "Неудавшаяся копия осталась в {0}.");
            Add("ui.auto.deleteFailedFolder", "Delete this folder", "Удалить эту папку");
            Add("ui.auto.savePointsNote", "Applying also saves the analysed viewpoints file. Cancelling changes nothing anywhere.", "Применение также сохранит проанализированные точки обзора. Отмена ничего нигде не меняет.");
            Add("ui.auto.lightingSelected", "Lighting operations selected: {0}.", "Выбрано операций освещения: {0}.");
            Add("ui.auto.group.toggleAll", "All", "Все");
            Add("ui.auto.group.toggleNone", "None", "Снять все");
            Add("ui.auto.prepGroup", "{0} objects (preparation only)", "Объектов: {0} (только подготовка)");
            Add("ui.auto.prepShow", "Show objects", "Показать объекты");
            Add("ui.auto.prepHide", "Hide objects", "Скрыть объекты");
            Add("ui.auto.skip.mergeChildren", "has children besides a plain renderer", "есть дети кроме простого рендерера");
            Add("ui.auto.skip.mergeComponent", "has a component besides Transform/MeshFilter/MeshRenderer", "есть компонент кроме Transform/MeshFilter/MeshRenderer");
            Add("ui.auto.skip.mergeParent", "different parents", "разные родители");
            Add("ui.auto.skip.mergeScene", "different scenes", "разные сцены");
            Add("ui.vp.stale", "The scene changed since the estimate — these numbers may be old.", "Сцена изменилась с момента оценки — эти числа могут быть устаревшими.");
            Add("ui.vp.reestimate", "Re-estimate", "Оценить заново");
            Add("ui.problems.headerDetails", "Run details", "Подробности прогона");
            Add("ui.auto.panel.open", "Session", "Сессия оптимизации");
            Add("ui.problems.hidden", "Hidden by the cards/search: {0}.", "Скрыто карточками/поиском: {0}.");
            Add("ui.problems.showHidden", "Show hidden", "Показать скрытые");
        }
    }
}
