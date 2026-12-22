import {useState} from "react"
import {Languages, Save} from "lucide-react"
import type {ScheduleResponse} from "@/api/endpoints/tgPosterAPI.schemas"
import {Button} from "@/components/ui/button"
import {Card, CardContent, CardDescription, CardHeader, CardTitle} from "@/components/ui/card"
import {Input} from "@/components/ui/input"
import {Label} from "@/components/ui/label"
import {Select, SelectContent, SelectItem, SelectTrigger, SelectValue} from "@/components/ui/select"

const languages = [
    ["ru", "Русский", "Новый выпуск выйдет в пятницу!"],
    ["en", "Английский", "The new episode is coming this Friday!"],
    ["es", "Испанский", "¡El nuevo episodio se estrena este viernes!"],
    ["de", "Немецкий", "Die neue Folge erscheint am Freitag!"],
    ["fr", "Французский", "Le nouvel épisode sort vendredi !"],
    ["it", "Итальянский", "Il nuovo episodio esce venerdì!"],
    ["pt", "Португальский", "O novo episódio sai na sexta-feira!"],
    ["pl", "Польский", "Nowy odcinek ukaże się w piątek!"],
    ["tr", "Турецкий", "Yeni bölüm cuma günü yayınlanacak!"],
    ["uk", "Украинский", "Новий випуск вийде в п’ятницю!"],
    ["kk", "Казахский", "Жаңа шығарылым жұма күні шығады!"],
    ["uz", "Узбекский", "Yangi son juma kuni chiqadi!"],
    ["ar", "Арабский", "ستصدر الحلقة الجديدة يوم الجمعة!"],
    ["zh", "Китайский", "新一期节目将于周五上线！"],
    ["ja", "Японский", "新しいエピソードは金曜日に公開されます！"],
    ["ko", "Корейский", "새 에피소드는 금요일에 공개됩니다!"],
]

const separators = [
    ["solid", "Сплошная линия", "────────────"],
    ["dashed", "Пунктир", "- - - - - - - -"],
    ["dots", "Точки", "• • •"],
    ["double", "Двойная линия", "════════════"],
    ["blank", "Пустая строка", ""],
]

interface ScheduleTranslationCardProps {
    schedule: ScheduleResponse
    isSaving: boolean
    onSave: (language: string, separator: string) => void
}

export function ScheduleTranslationCard({schedule, isSaving, onSave}: ScheduleTranslationCardProps) {
    const savedSeparator = schedule.translationSeparator ?? separators[0][2]
    const savedPreset = separators.find(([, , text]) => text === savedSeparator)
    const [language, setLanguage] = useState(schedule.translationLanguage ?? "")
    const [preset, setPreset] = useState(savedPreset?.[0] ?? "custom")
    const [custom, setCustom] = useState(savedPreset ? "" : savedSeparator)
    const separator = separators.find(([id]) => id === preset)?.[2] ?? custom.trim()
    const changed = language !== (schedule.translationLanguage ?? "") || (!!language && separator !== savedSeparator)
    const translation = languages.find(([code]) => code === language)?.[2]
    const original = language === "ru" ? languages[1][2] : languages[0][2]

    return (
        <Card>
            <CardHeader>
                <CardTitle className="flex items-center gap-2">
                    <Languages className="h-5 w-5"/> Автоперевод
                </CardTitle>
                <CardDescription>
                    Новые посты переводятся через OpenRouter. Посты в очереди сохраняют прежние настройки.
                </CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
                <div className="grid gap-4 sm:grid-cols-2">
                    <div className="space-y-2">
                        <Label htmlFor="translation-language">Язык перевода</Label>
                        <Select value={language || "off"} onValueChange={value => setLanguage(value === "off" ? "" : value)}
                                disabled={isSaving}>
                            <SelectTrigger id="translation-language" className="w-full"><SelectValue/></SelectTrigger>
                            <SelectContent>
                                <SelectItem value="off">Выключено</SelectItem>
                                {languages.map(([code, name]) => <SelectItem key={code} value={code}>{name}</SelectItem>)}
                            </SelectContent>
                        </Select>
                    </div>
                    {language && (
                        <div className="space-y-2">
                            <Label htmlFor="translation-separator">Разделитель перевода</Label>
                            <Select value={preset} onValueChange={setPreset} disabled={isSaving}>
                                <SelectTrigger id="translation-separator" className="w-full"><SelectValue/></SelectTrigger>
                                <SelectContent>
                                    {separators.map(([id, name, text]) => (
                                        <SelectItem key={id} value={id}>{name} {text}</SelectItem>
                                    ))}
                                    <SelectItem value="custom">Свой</SelectItem>
                                </SelectContent>
                            </Select>
                        </div>
                    )}
                </div>
                {language && preset === "custom" && (
                    <div className="space-y-2">
                        <Label htmlFor="custom-separator">Свой разделитель</Label>
                        <Input id="custom-separator" value={custom} onChange={event => setCustom(event.target.value)}
                               maxLength={100} placeholder="◇ ◆ ◇" disabled={isSaving}/>
                    </div>
                )}
                {language && (
                    <>
                        {!schedule.openRouterId && (
                            <p className="text-sm text-amber-700 dark:text-amber-400">
                                Подключите OpenRouter в настройках AI этого расписания, иначе посты выйдут без перевода.
                            </p>
                        )}
                        <div className="rounded-lg border bg-muted/40 p-4 text-sm">
                            <p className="mb-3 text-xs font-medium text-muted-foreground">Пример поста</p>
                            <div className="whitespace-pre-wrap break-words">
                                {[original, separator, translation, schedule.signatureEnabled
                                    ? schedule.signatureFooter?.replace(/<[^<>]+>/g, "") : null].filter(Boolean).join("\n\n")}
                            </div>
                        </div>
                        <p className="text-xs text-muted-foreground">
                            Если текст уже на выбранном языке или перевод не помещается в 4096 символов,
                            в канал уйдёт оригинал без разделителя.
                        </p>
                    </>
                )}
                <div className="flex justify-end">
                    <Button type="button" disabled={!changed || isSaving || (!!language && preset === "custom" && !separator)}
                            onClick={() => onSave(language, language ? separator : savedSeparator)}>
                        <Save className="mr-2 h-4 w-4"/> Сохранить автоперевод
                    </Button>
                </div>
            </CardContent>
        </Card>
    )
}
