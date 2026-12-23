// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const A = window.Anya;
    const { $, api, element, notify } = A;
    const panel = $('#searchSettings');
    const engines = {
        duckduckgo: 'DuckDuckGo',
        google: 'Google',
        bing: 'Bing',
        searxng: 'SearXNG',
        custom: 'Свой сервис JSON'
    };
    let renderedKey;

    function block(tag, style, ...children) {
        const node = element(tag);
        node.className = style;
        node.append(...children);
        return node;
    }

    function caption(text, help) {
        const title = element('span', text);
        title.append(element('small', help));
        return title;
    }

    function render(state, catalog) {
        const { search: saved, searchProviders: providers, tools } = state;
        const nextKey = JSON.stringify([saved, providers, tools.includes('web.search'), catalog]);
        if (nextKey === renderedKey) return;
        renderedKey = nextKey;
        panel.replaceChildren();
        if (!providers.length) {
            panel.append(element('p', 'Включите плагин веб-поиска в разделе «Инструменты».'));
            return;
        }

        const provider = element('select');
        provider.name = 'provider';
        for (const id of providers) provider.append(A.option(id, engines[id] || id));
        if (saved) provider.value = saved.provider;
        provider.disabled = catalog.providerLocked;

        const address = element('input');
        Object.assign(address, { name: 'endpoint', type: 'url', maxLength: 500, spellcheck: false });
        const help = element('small');
        const url = block('label', 'field', 'Адрес сервиса', address, help);

        const http = element('input');
        http.name = 'allowInsecureHttp';
        http.type = 'checkbox';
        http.checked = catalog.forcedAllowInsecureHttp ?? saved?.allowInsecureHttp ?? false;
        http.disabled = catalog.forcedAllowInsecureHttp != null;
        const allow = block('label', 'setting-row',
            caption('Разрешить HTTP вне localhost', 'Запросы по HTTP передаются без шифрования.'), http);

        const save = element('button', 'Сохранить поисковик');
        save.className = 'pink';
        save.type = 'submit';
        const status = element('p');
        status.setAttribute('role', 'status');
        const form = block('form', 'setting-group',
            block('label', 'setting-row', element('span', 'Поисковик'), provider), url, allow);
        if (catalog.providerLocked || catalog.endpointLocked || http.disabled)
            form.append(element('small', 'Заблокированные параметры заданы переменными окружения ANYA_WebSearch.'));
        if (!tools.includes('web.search'))
            form.append(element('small', 'Для поиска из чата включите web.search в разделе «Инструменты».'));
        if (!saved)
            form.append(element('small', 'Текущий поисковик недоступен. Выберите другой и сохраните настройки.'));
        form.append(block('div', 'actions', save), status);
        panel.append(form);

        const drafts = new Map(saved ? [[saved.provider, saved.endpoint]] : []);
        address.oninput = () => drafts.set(provider.value, address.value);
        provider.onchange = () => {
            const custom = provider.value === 'custom';
            const needsUrl = custom || provider.value === 'searxng';
            url.hidden = allow.hidden = !needsUrl;
            address.required = needsUrl;
            address.disabled = !needsUrl || catalog.endpointLocked;
            address.value = drafts.get(provider.value) || '';
            address.placeholder = catalog.endpointLocked ? 'Задан переменной окружения'
                : custom ? 'https://example.org/api/search' : 'https://searx.example.org/';
            help.textContent = custom
                ? 'Сервис получает параметры q и limit. В ответе нужен массив результатов с полями title, url и snippet.'
                : 'Укажите корневой адрес SearXNG с поддержкой JSON. Путь /search добавится автоматически.';
            status.textContent = '';
        };
        provider.onchange();
        form.onsubmit = async event => {
            event.preventDefault();
            if (save.disabled) return;
            form.inert = save.disabled = true;
            try {
                const reply = await api('search', {
                    provider: provider.value,
                    endpoint: address.disabled ? '' : address.value.trim(),
                    allowInsecureHttp: http.checked
                });
                await A.refresh();
                notify(reply.text);
            } catch (error) {
                status.textContent = error.message;
            } finally {
                form.inert = save.disabled = false;
            }
        };
    }

    function error(message, retry) {
        renderedKey = null;
        const button = element('button', 'Повторить');
        button.className = 'outline';
        button.type = 'button';
        button.onclick = retry;
        panel.replaceChildren(element('p', message), button);
    }

    A.searchSettings = { render, error };
})();
