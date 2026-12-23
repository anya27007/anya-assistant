// SPDX-License-Identifier: GPL-3.0-or-later

(() => {
    'use strict';
    const { api, $, notify, element } = window.Anya;
    const editor = $('#voiceSettings');

    function button(title, click, style = 'outline') {
        const node = element('button', title);
        node.type = 'button';
        node.className = style;
        node.onclick = click;
        return node;
    }

    function group(title) {
        const section = element('div');
        section.className = 'setting-group';
        section.append(element('h3', title));
        editor.append(section);
        return section;
    }

    function render(data, callbacks, draft = data.settings) {
        const settings = { ...draft };
        editor.replaceChildren();
        if (data.warning) editor.append(element('p', data.warning));
        const status = element('p');
        status.setAttribute('role', 'status');

        function row(section, title, name, input) {
            const label = element('label');
            label.className = 'setting-row';
            input.name = name;
            input.value = settings[name];
            label.append(element('span', title), input);
            section.append(label);
            return label.firstElementChild;
        }

        function select(section, title, name, choices, fallback) {
            const input = element('select');
            input.add(new Option(fallback, ''));
            for (const { id, name } of choices)
                input.add(new Option(name + (id.startsWith('user:') ? ' · Моя модель' : ''), id));
            const current = settings[name];
            if (current && !choices.some(item => item.id === current)) {
                const missing = new Option('Недоступно · ' + current, current);
                missing.disabled = true;
                input.add(missing);
            }
            row(section, title, name, input);
            input.onchange = () => { settings[name] = input.value; };
        }

        function range(section, title, name, min, max, step, unit) {
            const input = element('input');
            Object.assign(input, { type: 'range', min, max, step });
            const caption = row(section, title, name, input);
            const value = element('small');
            caption.append(value);
            input.oninput = () => {
                settings[name] = input.valueAsNumber;
                value.textContent = ' ' + settings[name] + ' ' + unit;
                input.setAttribute('aria-valuetext', value.textContent.trim());
            };
            input.oninput();
        }

        const output = group('Озвучивание');
        const speaker = data.speakers[0];
        select(output, 'Голос', 'speaker', data.speakers, speaker ? 'Авто · ' + speaker.name : 'Нет голосов');
        range(output, 'Скорость', 'speed', 70, 150, 5, '%');
        range(output, 'Высота тона в полутонах', 'pitch', -6, 6, 1, '');
        range(output, 'Громкость', 'volume', 0, 100, 1, '%');
        const preview = button('Прослушать пример', () => callbacks.preview({ ...settings }, preview));
        preview.disabled = !speaker;
        output.append(preview);
        if (!speaker) output.append(element('small', 'Для озвучивания установите голос Windows или модель Piper.'));

        const input = group('Распознавание речи');
        const recognizer = data.recognizers[0];
        select(input, 'Микрофон', 'microphone',
            data.microphones.map(name => ({ id: name, name })), 'Системный');
        select(input, 'Модель', 'recognizer', data.recognizers,
            recognizer ? 'Авто · ' + recognizer.name : 'Модель не установлена');
        range(input, 'Пауза до отправки', 'silenceMs', 400, 3000, 100, 'мс');
        range(input, 'Максимум на фразу', 'maxSeconds', 5, 60, 5, 'с');
        if (!recognizer) input.append(element('small', 'Голосовой ввод недоступен. Установите модель распознавания.'));

        const details = element('details');
        details.append(element('summary', 'Как добавить модель'),
            element('p', 'Распакуйте совместимую модель sherpa-onnx в отдельную подпапку и обновите список. ' +
                'Используйте vits-piper-* для синтеза и sherpa-onnx-streaming-* для распознавания Zipformer INT8.'),
            element('code', data.modelsDirectory));
        input.append(details);

        async function request(save) {
            editor.inert = true;
            try {
                const result = save ? await api('voiceSave', { settings }) : await api('voiceSettings');
                render(result, callbacks, save ? result.settings : settings);
                if (save) {
                    await callbacks.refresh();
                    notify('Настройки голоса сохранены');
                }
            } catch (error) {
                status.textContent = error.message;
                notify(error.message);
            } finally { editor.inert = false; }
        }

        const actions = element('div');
        actions.className = 'actions';
        actions.append(button('Обновить список', () => request(false)),
            button('По умолчанию', () => render(data, callbacks, data.defaults)),
            button('Сохранить', () => request(true), 'pink'));
        editor.append(status, actions);
    }

    async function init(callbacks) {
        editor.replaceChildren(element('p', 'Загрузка устройств и голосов…'));
        try { render(await api('voiceSettings'), callbacks); }
        catch (error) {
            editor.replaceChildren(element('p', error.message), button('Повторить', () => init(callbacks)));
        }
    }

    window.Anya.voiceSettings = { init };
})();
