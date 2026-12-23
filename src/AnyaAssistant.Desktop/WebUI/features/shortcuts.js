// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const { $, api, element, notify } = window.Anya;
    const titles = {
        toggleWindow: 'Показать или скрыть окно',
        activateVoice: 'Вызвать голосовой ввод',
        chat: 'Чат',
        voice: 'Голосовой режим',
        history: 'История',
        settings: 'Настройки',
        newChat: 'Новый чат',
        search: 'Поиск по истории',
        cancel: 'Остановить и вернуться в чат',
        send: 'Отправить сообщение',
        lineBreak: 'Новая строка'
    };
    const globalActions = ['toggleWindow', 'activateVoice'];
    const composerActions = ['send', 'lineBreak'];
    const editor = $('#shortcutSettings');
    let actions, recording, active = {};

    function label(name) {
        return (active[name] || '').replace('Escape', 'Esc').replaceAll('+', ' + ');
    }

    function apply(settings) {
        active = settings.shortcuts;
        for (const button of document.querySelectorAll('nav button[data-page]')) {
            const hint = button.querySelector('small');
            if (hint) hint.textContent = label(button.dataset.page);
        }
        const hint = $('#compose small');
        if (!hint) return;
        hint.replaceChildren();
        for (const [name, text] of [['send', 'отправить'], ['lineBreak', 'новая строка']]) {
            if (!active[name]) continue;
            if (hint.childNodes.length) hint.append(' • ');
            hint.append(element('kbd', label(name)), ' ' + text);
        }
    }

    // Используем физические клавиши, чтобы сочетания работали в обеих раскладках.
    function bindingFor(event) {
        const key = event.code.replace(/^(Key|Digit)/, '').replace(/^NumpadEnter$/, 'Enter');
        if (!/^(?:[A-Z0-9]|F(?:[1-9]|1\d|2[0-4])|Enter|Space|Escape|Home|End|Insert|Delete|Backspace|PageUp|PageDown|Arrow(?:Up|Down|Left|Right))$/.test(key))
            return '';
        return [event.ctrlKey && 'Ctrl', event.altKey && 'Alt', event.shiftKey && 'Shift', key]
            .filter(Boolean).join('+');
    }

    function onKey(event) {
        if (event.isComposing || event.metaKey || event.defaultPrevented || $('dialog[open]')) return;
        const binding = bindingFor(event);
        if (recording) {
            if (event.code === 'Tab') return;
            event.preventDefault();
            if (event.repeat || /^(Control|Alt|Shift)/.test(event.code)) return;
            if (binding) recording(binding);
            else notify('Выберите букву, цифру, F-клавишу, Enter, пробел или клавишу навигации.');
            return;
        }
        if (!binding) return;
        const name = Object.keys(active).find(key => active[key] === binding);
        if (!name || globalActions.includes(name)) return;
        const input = $('#compose textarea');
        if (composerActions.includes(name) && event.target !== input) return;
        if (name === 'lineBreak' && (binding === 'Enter' || binding === 'Shift+Enter')) return;
        event.preventDefault();
        if (event.repeat) return;
        if (name === 'lineBreak') {
            if (input.readOnly || input.value.length - (input.selectionEnd - input.selectionStart) >= input.maxLength) return;
            input.setRangeText('\n', input.selectionStart, input.selectionEnd, 'end');
            input.dispatchEvent(new Event('input', { bubbles: true }));
        } else actions[name]();
    }

    function action(name) {
        if (name === 'hidden') {
            recording?.();
            return actions?.hidden();
        }
        if (!globalActions.includes(name)) return;
        if (recording) return recording(active[name]);
        if (name === 'toggleWindow') {
            api('desktopHide').catch(error => notify(error.message));
        } else if (!$('dialog[open]')) actions?.activateVoice();
    }

    function group(title) {
        const block = element('div');
        block.className = 'setting-group';
        block.append(element('h3', title));
        editor.append(block);
        return block;
    }

    function checkbox(group, title, checked) {
        const row = element('label');
        row.className = 'setting-row';
        const box = element('input');
        box.type = 'checkbox';
        box.checked = checked;
        row.append(element('span', title), box);
        group.append(row);
        return box;
    }

    function button(text, handle, style = 'outline') {
        const control = element('button', text);
        control.type = 'button';
        control.className = style;
        control.onclick = handle;
        return control;
    }

    function render({ settings, defaults, warning }) {
        const draft = { ...settings.shortcuts };
        editor.replaceChildren();
        const warningMessage = element('p', warning || '');
        if (warning) editor.append(warningMessage);
        const background = group('Работа в фоне');
        const close = checkbox(background, 'Оставлять в трее при закрытии окна', settings.closeToTray);
        const hidden = checkbox(background, 'Запускать в трее', settings.startHidden);
        background.append(element('small', 'Для полного выхода откройте меню значка Ани в трее и выберите «Выход».'));
        const global = group('Глобальные сочетания');
        global.append(element('small', 'Нажмите на сочетание и введите новое. Для отмены нажмите ещё раз. Для вызова из любой программы нужен Ctrl или Alt.'));
        const local = group('В окне приложения');
        const status = element('p');
        status.setAttribute('role', 'status');
        const controls = element('div');
        controls.className = 'actions';
        const save = button('Сохранить', async () => {
            editor.inert = true;
            try {
                const result = await api('desktopSave', {
                    closeToTray: close.checked, startHidden: hidden.checked, shortcuts: draft
                });
                apply(result.settings);
                status.textContent = '';
                warningMessage.remove();
                notify('Настройки окна и клавиш сохранены');
            } catch (error) {
                status.textContent = error.message;
                notify(error.message);
            } finally {
                editor.inert = false;
            }
        }, 'pink');

        const refresh = [];
        function update() {
            for (const draw of refresh) draw();
            const names = Object.keys(draft);
            const first = names.find(name => draft[name] && names.some(other => name !== other && draft[name] === draft[other]));
            save.disabled = Boolean(first);
            status.textContent = first ? 'Повторяется ' + draft[first] + '. Измените одно из совпадающих сочетаний.' : '';
            if (first) notify(status.textContent);
        }

        for (const [name, title] of Object.entries(titles)) {
            const row = element('div');
            row.className = 'setting-row';
            const buttons = element('div');
            buttons.className = 'actions';
            const record = button('', () => {
                if (recording) return finish();
                record.focus();
                record.textContent = 'Нажмите клавиши…';
                record.setAttribute('aria-pressed', 'true');
                recording = value => {
                    if (!value) return finish();
                    const globalKey = globalActions.includes(name);
                    const hasModifier = /^(Ctrl|Alt)\+/.test(value);
                    const localKey = value === 'Escape' || /^(Shift\+)?F\d+$/.test(value)
                        || (composerActions.includes(name) && /^(Shift\+)?Enter$/.test(value));
                    if (!hasModifier && (globalKey || !localKey)) return notify('Добавьте Ctrl или Alt.');
                    if (globalKey && value.endsWith('+F12')) return notify('F12 зарезервирована Windows.');
                    draft[name] = value;
                    finish();
                    update();
                };
            });
            function finish() {
                recording = null;
                record.setAttribute('aria-pressed', 'false');
                record.textContent = draft[name] || 'Назначить';
            }
            record.onblur = finish;
            const remove = button('Отключить', () => {
                draft[name] = '';
                update();
            });
            remove.setAttribute('aria-label', 'Отключить сочетание «' + title + '»');
            refresh.push(() => {
                finish();
                record.setAttribute('aria-label', title + ' — ' + record.textContent);
                remove.disabled = !draft[name];
                record.setAttribute('aria-invalid', String(Boolean(draft[name]) &&
                    Object.keys(draft).some(other => other !== name && draft[other] === draft[name])));
            });
            buttons.append(record, remove);
            row.append(element('span', title), buttons);
            (globalActions.includes(name) ? global : local).append(row);
        }
        const reset = button('Вернуть стандартные клавиши', () => {
            Object.assign(draft, defaults);
            update();
        });
        controls.append(reset, save);
        editor.append(status, controls);
        update();
    }

    async function init(callbacks) {
        actions = callbacks;
        try {
            const state = await api('desktop');
            apply(state.settings);
            render(state);
            if (state.warning) notify(state.warning);
            document.addEventListener('keydown', onKey, true);
            window.addEventListener('blur', () => recording?.());
        } catch (error) {
            editor.textContent = error.message;
        }
    }

    window.Anya.shortcuts = { init, action, label };
})();
