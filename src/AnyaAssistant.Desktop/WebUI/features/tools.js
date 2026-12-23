// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, element, notify } = A;
    const panel = $('#toolSettings');
    const pluginNames = { 'anya.code': 'Файлы и Git', 'anya.system': 'Система', 'anya.web': 'Интернет' };
    const toolNames = {
        'code.list_files': 'Список файлов', 'code.read_file': 'Чтение файла', 'code.write_file': 'Запись файла',
        'code.edit_file': 'Правка файла', 'code.delete_file': 'Удаление файла', 'code.search_files': 'Поиск по файлам',
        'code.git_status': 'Состояние репозитория', 'code.git_log': 'История коммитов', 'code.git_diff': 'Различия Git',
        'code.git_branch': 'Ветки Git', 'code.git_commit': 'Создание коммита', 'system.get_datetime': 'Дата и время',
        'system.get_system_info': 'Информация о системе', 'system.get_environment': 'Переменные окружения',
        'system.list_processes': 'Список процессов', 'system.open_app': 'Запуск приложения',
        'system.run_command': 'Команда терминала', 'web.search': 'Веб-поиск', 'web.fetch': 'Чтение страницы',
        'web.find_site': 'Поиск сайта', 'web.open': 'Открытие сайта'
    };
    const risks = {
        Safe: 'Низкий риск', Moderate: 'Умеренный риск', Dangerous: 'Высокий риск',
        Critical: 'Критический риск'
    };
    let catalog;
    let state;

    function block(tag, style, ...children) {
        const node = element(tag);
        node.className = style;
        node.append(...children);
        return node;
    }

    function button(text, click) {
        const node = element('button', text);
        node.className = click ? 'outline' : 'pink';
        node.type = click ? 'button' : 'submit';
        node.onclick = click || null;
        return node;
    }

    function caption(text, help) {
        const title = element('span', text);
        title.append(element('small', help));
        return title;
    }

    const filter = element('input');
    filter.type = 'search';
    filter.placeholder = 'Поиск по плагинам и инструментам';
    filter.setAttribute('aria-label', filter.placeholder);
    const list = element('div');
    const empty = element('p', 'Ничего не найдено.');
    const expanded = new Set();
    const runners = new Map();

    function toggle(target, name, checked, text) {
        const box = element('input');
        box.type = 'checkbox';
        box.checked = checked;
        box.setAttribute('aria-label', text);
        box.onchange = async () => {
            panel.inert = true;
            try {
                catalog = await api('toolToggle', { target, name, enabled: box.checked });
                renderTools();
                await A.refresh();
            } catch (error) {
                box.checked = checked;
                notify(error.message);
            } finally {
                panel.inert = false;
            }
        };
        return box;
    }

    function toolRow(tool) {
        const title = toolNames[tool.name] || tool.name;
        const info = caption(title, [title === tool.name ? '' : tool.name, risks[tool.risk]].filter(Boolean).join(' · '));
        const box = toggle('tool', tool.name, tool.enabled, title);
        const row = element('div');
        row.dataset.match = [title, tool.name, tool.description].join(' ').toLowerCase();
        const open = button('Запуск', () => {
            let form = runners.get(tool.name);
            if (!form) {
                form = A.toolRunner.create(tool);
                runners.set(tool.name, form);
                row.append(form);
            } else form.hidden = !form.hidden;
            open.setAttribute('aria-expanded', String(!form.hidden));
        });
        open.setAttribute('aria-label', 'Запуск · ' + title);
        open.disabled = !tool.enabled;
        const form = runners.get(tool.name);
        if (form && !tool.enabled) form.hidden = true;
        open.setAttribute('aria-expanded', String(!!form && !form.hidden));
        row.append(block('div', 'setting-row', info, block('div', 'actions', open, box)));
        if (form) row.append(form);
        return row;
    }

    function renderTools() {
        list.replaceChildren();
        for (const plugin of catalog.plugins) {
            const title = pluginNames[plugin.id] || plugin.name;
            const trust = plugin.trusted == null ? 'Не загружен' : plugin.trusted ? 'Доверенный' : 'Ограниченный';
            const info = caption(title, [plugin.id, plugin.version, trust].join(' · '));
            const group = block('div', 'setting-group',
                block('label', 'setting-row', info, toggle('plugin', plugin.id, plugin.enabled, title)));
            group.dataset.match = [title, plugin.name, plugin.id].join(' ').toLowerCase();
            if (plugin.enabled && plugin.tools.length) {
                const details = element('details');
                const count = plugin.tools.filter(t => t.enabled).length;
                details.open = expanded.has(plugin.id);
                details.ontoggle = () => {
                    if (details.isConnected && !filter.value.trim())
                        details.open ? expanded.add(plugin.id) : expanded.delete(plugin.id);
                };
                details.append(element('summary', 'Инструменты · ' + count + ' из ' + plugin.tools.length),
                    ...plugin.tools.map(toolRow));
                group.append(details);
            }
            list.append(group);
        }
        filter.oninput();
    }

    filter.oninput = () => {
        const query = filter.value.trim().toLowerCase();
        for (const [index, group] of [...list.children].entries()) {
            const matches = group.dataset.match.includes(query);
            const rows = [...group.querySelectorAll('details > [data-match]')];
            for (const row of rows) row.hidden = !matches && !row.dataset.match.includes(query);
            group.hidden = !matches && rows.every(row => row.hidden);
            const details = group.querySelector('details');
            if (details) details.open = !!query || expanded.has(catalog.plugins[index].id);
        }
        empty.hidden = !catalog.plugins.length || !!list.querySelector('.setting-group:not([hidden])');
    };

    async function init() {
        if (A.offline) return;
        try {
            catalog = await api('toolSettings');
            panel.replaceChildren();
            if (catalog.plugins.length) {
                panel.append(block('label', 'field', filter), list, empty);
                renderTools();
            } else panel.append(element('p', 'Плагины не загружены. Проверьте раздел «Данные и папки».'));
            for (const failure of catalog.failures)
                panel.append(block('div', 'setting-group', element('small', failure.directory), element('p', failure.message)));
            if (state) A.searchSettings.render(state, catalog);
        } catch (error) {
            panel.replaceChildren(element('p', error.message), button('Повторить', init));
            A.searchSettings.error(error.message, init);
        }
    }

    function render(next) {
        state = next;
        if (catalog) A.searchSettings.render(state, catalog);
    }

    A.tools = { init, render };
})();
