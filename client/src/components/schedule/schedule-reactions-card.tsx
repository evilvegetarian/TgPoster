import {useEffect, useMemo, useState} from "react"
import {ChevronDown, ChevronUp, Save, Shuffle, SmilePlus, Trash2, X} from "lucide-react"
import type {ScheduleReactionMode, ScheduleResponse} from "@/api/endpoints/tgPosterAPI.schemas.ts"
import {Badge} from "@/components/ui/badge.tsx"
import {Button} from "@/components/ui/button.tsx"
import {Card, CardContent, CardDescription, CardHeader, CardTitle} from "@/components/ui/card.tsx"
import {Label} from "@/components/ui/label.tsx"
import {Switch} from "@/components/ui/switch.tsx"
import {
    formatReactionDisplay,
    OTHER_TELEGRAM_REACTIONS,
    POPULAR_TELEGRAM_REACTIONS,
} from "@/utils/telegram-reactions.ts"

interface ScheduleReactionsCardProps {
    schedule: ScheduleResponse
    isSaving: boolean
    onSave: (mode: ScheduleReactionMode, emojis: string[]) => void
}

export function ScheduleReactionsCard({schedule, isSaving, onSave}: ScheduleReactionsCardProps) {
    const [modeDraft, setModeDraft] = useState<ScheduleReactionMode>(schedule.reactionMode)
    const [emojisDraft, setEmojisDraft] = useState<string[]>(schedule.reactionEmojis ?? [])
    const [showAll, setShowAll] = useState(false)

    useEffect(() => {
        setModeDraft(schedule.reactionMode)
        setEmojisDraft(schedule.reactionEmojis ?? [])
    }, [schedule.id, schedule.reactionMode, schedule.reactionEmojis])

    const savedEmojis = schedule.reactionEmojis ?? []
    const isEnabled = modeDraft !== "Off"

    const isDirty = useMemo(() => {
        if (modeDraft !== schedule.reactionMode) {
            return true
        }
        if (emojisDraft.length !== savedEmojis.length) {
            return true
        }
        return emojisDraft.some((emoji, idx) => emoji !== savedEmojis[idx])
    }, [modeDraft, emojisDraft, schedule.reactionMode, savedEmojis])

    const isValid = modeDraft !== "Selected" || emojisDraft.length > 0

    const handleToggleEnabled = (checked: boolean) => {
        if (!checked) {
            setModeDraft("Off")
            return
        }
        setModeDraft(emojisDraft.length > 0 ? "Selected" : "Random")
    }

    const handleToggleEmoji = (emoji: string) => {
        setEmojisDraft(prev =>
            prev.includes(emoji) ? prev.filter(item => item !== emoji) : [...prev, emoji]
        )
    }

    const handleSave = () => {
        if (!isValid || !isDirty || isSaving) {
            return
        }
        onSave(modeDraft, emojisDraft)
    }

    return (
        <Card>
            <CardHeader>
                <CardTitle className="flex items-center gap-2">
                    <SmilePlus className="h-5 w-5"/>
                    Реакции на посты
                </CardTitle>
                <CardDescription>
                    Бот автоматически ставит 1 реакцию под каждым опубликованным постом этого расписания
                </CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
                <div className="flex items-center justify-between rounded-lg border p-4">
                    <Label htmlFor="edit-schedule-reactions-enabled" className="text-sm">
                        Ставить реакцию на посты
                    </Label>
                    <Switch
                        id="edit-schedule-reactions-enabled"
                        checked={isEnabled}
                        onCheckedChange={handleToggleEnabled}
                        disabled={isSaving}
                    />
                </div>

                {isEnabled && (
                    <div className="space-y-4">
                        <div className="space-y-2">
                            <Label className="text-sm">Режим выбора</Label>
                            <div className="flex flex-wrap gap-2">
                                <Button
                                    type="button"
                                    size="sm"
                                    variant={modeDraft === "Selected" ? "default" : "outline"}
                                    onClick={() => setModeDraft("Selected")}
                                    disabled={isSaving}
                                >
                                    <SmilePlus className="h-4 w-4 mr-1.5"/>
                                    Из выбранных
                                </Button>
                                <Button
                                    type="button"
                                    size="sm"
                                    variant={modeDraft === "Random" ? "default" : "outline"}
                                    onClick={() => setModeDraft("Random")}
                                    disabled={isSaving}
                                >
                                    <Shuffle className="h-4 w-4 mr-1.5"/>
                                    Случайная из всех
                                </Button>
                            </div>
                            <p className="text-xs text-muted-foreground">
                                Telegram позволяет боту поставить максимум 1 реакцию на пост. Если выбрано несколько —
                                на каждый пост выбирается случайная из списка.
                            </p>
                        </div>

                        {modeDraft === "Selected" && (
                            <div className="space-y-3">
                                <div className="flex items-center justify-between gap-2">
                                    <div className="flex items-center gap-2">
                                        <Label className="text-sm">Выбрано</Label>
                                        <Badge variant="secondary">{emojisDraft.length}</Badge>
                                    </div>
                                    {emojisDraft.length > 0 && (
                                        <Button
                                            type="button"
                                            size="sm"
                                            variant="ghost"
                                            onClick={() => setEmojisDraft([])}
                                            disabled={isSaving}
                                        >
                                            <Trash2 className="h-3.5 w-3.5 mr-1"/>
                                            Очистить
                                        </Button>
                                    )}
                                </div>

                                {emojisDraft.length === 0 ? (
                                    <p className="text-xs text-destructive">
                                        Выберите хотя бы одну реакцию
                                    </p>
                                ) : (
                                    <div className="flex flex-wrap gap-1.5 rounded-lg border p-2.5">
                                        {emojisDraft.map((emoji) => (
                                            <Badge
                                                key={emoji}
                                                variant="secondary"
                                                className="cursor-pointer select-none gap-1 px-2 py-1 text-base"
                                                onClick={() => !isSaving && handleToggleEmoji(emoji)}
                                            >
                                                <span>{formatReactionDisplay(emoji)}</span>
                                                <X className="h-3 w-3 text-muted-foreground"/>
                                            </Badge>
                                        ))}
                                    </div>
                                )}

                                <div className="space-y-2">
                                    <Label className="text-xs text-muted-foreground">Популярные</Label>
                                    <div className="grid grid-cols-8 gap-1.5 sm:grid-cols-10">
                                        {POPULAR_TELEGRAM_REACTIONS.map((emoji) => {
                                            const active = emojisDraft.includes(emoji)
                                            return (
                                                <Button
                                                    key={emoji}
                                                    type="button"
                                                    size="sm"
                                                    variant={active ? "default" : "outline"}
                                                    className="h-9 px-0 text-lg"
                                                    onClick={() => handleToggleEmoji(emoji)}
                                                    disabled={isSaving}
                                                >
                                                    {formatReactionDisplay(emoji)}
                                                </Button>
                                            )
                                        })}
                                    </div>
                                </div>

                                <div className="space-y-2">
                                    <Button
                                        type="button"
                                        size="sm"
                                        variant="ghost"
                                        className="px-2 text-xs"
                                        onClick={() => setShowAll(prev => !prev)}
                                    >
                                        {showAll ? (
                                            <>
                                                <ChevronUp className="h-3.5 w-3.5 mr-1"/>
                                                Скрыть остальные реакции
                                            </>
                                        ) : (
                                            <>
                                                <ChevronDown className="h-3.5 w-3.5 mr-1"/>
                                                Показать все стандартные реакции ({OTHER_TELEGRAM_REACTIONS.length})
                                            </>
                                        )}
                                    </Button>

                                    {showAll && (
                                        <div className="grid grid-cols-8 gap-1.5 sm:grid-cols-10">
                                            {OTHER_TELEGRAM_REACTIONS.map((emoji) => {
                                                const active = emojisDraft.includes(emoji)
                                                return (
                                                    <Button
                                                        key={emoji}
                                                        type="button"
                                                        size="sm"
                                                        variant={active ? "default" : "outline"}
                                                        className="h-9 px-0 text-lg"
                                                        onClick={() => handleToggleEmoji(emoji)}
                                                        disabled={isSaving}
                                                    >
                                                        {formatReactionDisplay(emoji)}
                                                    </Button>
                                                )
                                            })}
                                        </div>
                                    )}
                                </div>
                            </div>
                        )}
                    </div>
                )}

                <div className="flex justify-end">
                    <Button
                        type="button"
                        onClick={handleSave}
                        disabled={isSaving || !isDirty || !isValid}
                    >
                        <Save className="h-4 w-4 mr-2"/>
                        Сохранить реакции
                    </Button>
                </div>
            </CardContent>
        </Card>
    )
}
