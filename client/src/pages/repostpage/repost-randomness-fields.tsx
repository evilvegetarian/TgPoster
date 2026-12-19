import {z} from "zod";
import {type Control, type Path, type PathValue, type UseFormReturn, useWatch} from "react-hook-form";
import {
    FormControl,
    FormDescription,
    FormField,
    FormItem,
    FormLabel,
    FormMessage,
} from "@/components/ui/form";
import {Input} from "@/components/ui/input";
import {
    Select,
    SelectContent,
    SelectItem,
    SelectTrigger,
    SelectValue,
} from "@/components/ui/select";
import {Switch} from "@/components/ui/switch";
import {RepostPoolRepeatMode, RepostSourceMode} from "@/api/endpoints/tgPosterAPI.schemas.ts";

const INHERIT_MODE = "__inherit__";

export const REPOST_SOURCE_MODE_LABELS: Record<RepostSourceMode, string> = {
    ScheduleOnly: "Только посты канала",
    MediaPoolOnly: "Только пул медиа",
    Mixed: "Микс: канал + пул",
};

export const REPOST_POOL_REPEAT_MODE_LABELS: Record<RepostPoolRepeatMode, string> = {
    CycleLeastRecent: "По кругу (с анти-повтором)",
    OncePerChat: "Не больше 1 раза в каждый чат",
    OnceGlobal: "Одноразовые (1 отправка всего)",
    CooldownDays: "Не чаще чем раз в N дней",
};

// Общие поля рандомизации репоста: используются и в настройках канала,
// и в общих настройках RepostSettings
export const repostRandomnessShape = {
    delayMinSeconds: z.coerce.number().int().min(0, "Не может быть отрицательным"),
    delayMaxSeconds: z.coerce.number().int().min(0, "Не может быть отрицательным"),
    repostEveryNth: z.coerce.number().int().min(1, "Минимум 1"),
    skipProbability: z.coerce.number().int().min(0, "Минимум 0").max(100, "Максимум 100"),
    maxRepostsPerDay: z.coerce.number().int().min(1, "Минимум 1").nullable(),
    dropAuthor: z.boolean(),
    dropMediaCaptions: z.boolean(),
    removeSignature: z.boolean(),
    removeLinks: z.boolean(),
    sourceModeOverride: z.nativeEnum(RepostSourceMode).nullable(),
};

export const delayRangeCheck = (data: {delayMinSeconds: number; delayMaxSeconds: number}) =>
    data.delayMaxSeconds >= data.delayMinSeconds;

export const delayRangeError = {
    message: "Максимальная задержка не может быть меньше минимальной",
    path: ["delayMaxSeconds"],
};

export const captionDropCheck = (data: {dropAuthor: boolean; dropMediaCaptions: boolean}) =>
    !data.dropMediaCaptions || data.dropAuthor;

export const captionDropError = {
    message: "Подпись к медиа можно убрать, только если не указывать исходный канал",
    path: ["dropMediaCaptions"],
};

export type RepostRandomnessValues = z.infer<z.ZodObject<typeof repostRandomnessShape>>;

interface RepostRandomnessFieldsProps<T extends RepostRandomnessValues> {
    form: UseFormReturn<T>;
    disabled: boolean;
}

export function RepostRandomnessFields<T extends RepostRandomnessValues>({
    form,
    disabled,
}: RepostRandomnessFieldsProps<T>) {
    const control = form.control as unknown as Control<RepostRandomnessValues>;
    const dropAuthor = useWatch({control, name: "dropAuthor"});
    const dropMediaCaptions = useWatch({control, name: "dropMediaCaptions"});

    return (
        <>
            <FormField
                control={control}
                name="sourceModeOverride"
                render={({field}) => (
                    <FormItem>
                        <FormLabel>Источник контента для чата</FormLabel>
                        <Select
                            value={field.value ?? INHERIT_MODE}
                            onValueChange={(value) =>
                                field.onChange(value === INHERIT_MODE ? null : (value as RepostSourceMode))
                            }
                            disabled={disabled}
                        >
                            <FormControl>
                                <SelectTrigger>
                                    <SelectValue placeholder="Как в кампании"/>
                                </SelectTrigger>
                            </FormControl>
                            <SelectContent>
                                <SelectItem value={INHERIT_MODE}>Как в кампании</SelectItem>
                                <SelectItem value={RepostSourceMode.ScheduleOnly}>
                                    {REPOST_SOURCE_MODE_LABELS.ScheduleOnly}
                                </SelectItem>
                                <SelectItem value={RepostSourceMode.MediaPoolOnly}>
                                    {REPOST_SOURCE_MODE_LABELS.MediaPoolOnly}
                                </SelectItem>
                                <SelectItem value={RepostSourceMode.Mixed}>
                                    {REPOST_SOURCE_MODE_LABELS.Mixed}
                                </SelectItem>
                            </SelectContent>
                        </Select>
                        <FormDescription>
                            Позволяет выбрать отдельный источник для конкретного чата
                        </FormDescription>
                        <FormMessage/>
                    </FormItem>
                )}
            />

            <FormField
                control={control}
                name="dropAuthor"
                render={({field}) => (
                    <FormItem className="flex items-center justify-between rounded-lg border p-3">
                        <div>
                            <FormLabel>Указывать исходный канал (репост)</FormLabel>
                            <FormDescription>
                                Если выключить, сообщение уйдёт как обычный пост от аккаунта без пометки «Переслано от»
                            </FormDescription>
                        </div>
                        <FormControl>
                            <Switch
                                checked={!field.value}
                                onCheckedChange={(checked) => {
                                    field.onChange(!checked);
                                    if (checked) {
                                        form.setValue(
                                            "dropMediaCaptions" as Path<T>,
                                            false as PathValue<T, Path<T>>,
                                        );
                                        form.setValue(
                                            "removeSignature" as Path<T>,
                                            false as PathValue<T, Path<T>>,
                                        );
                                        form.setValue(
                                            "removeLinks" as Path<T>,
                                            false as PathValue<T, Path<T>>,
                                        );
                                    }
                                }}
                                disabled={disabled}
                            />
                        </FormControl>
                    </FormItem>
                )}
            />

            {dropAuthor && (
                <>
                    <FormField
                        control={control}
                        name="dropMediaCaptions"
                        render={({field}) => (
                            <FormItem className="flex items-center justify-between rounded-lg border p-3">
                                <div>
                                    <FormLabel>Сохранять текст (подпись к медиа)</FormLabel>
                                    <FormDescription>
                                        Если выключить, у фото и видео не будет текста; чисто текстовые посты уйдут как есть
                                    </FormDescription>
                                    <FormMessage/>
                                </div>
                                <FormControl>
                                    <Switch
                                        checked={!field.value}
                                        onCheckedChange={(checked) => field.onChange(!checked)}
                                        disabled={disabled}
                                    />
                                </FormControl>
                            </FormItem>
                        )}
                    />

                    <FormField
                        control={control}
                        name="removeSignature"
                        render={({field}) => (
                            <FormItem className="flex items-center justify-between rounded-lg border p-3">
                                <div>
                                    <FormLabel>Оставлять подпись канала</FormLabel>
                                    <FormDescription>
                                        Если выключить, подпись расписания не добавляется к постам из канала
                                    </FormDescription>
                                </div>
                                <FormControl>
                                    <Switch
                                        checked={!field.value}
                                        onCheckedChange={(checked) => field.onChange(!checked)}
                                        disabled={disabled || dropMediaCaptions}
                                    />
                                </FormControl>
                            </FormItem>
                        )}
                    />

                    <FormField
                        control={control}
                        name="removeLinks"
                        render={({field}) => (
                            <FormItem className="flex items-center justify-between rounded-lg border p-3">
                                <div>
                                    <FormLabel>Удалять ссылки и @упоминания</FormLabel>
                                    <FormDescription>
                                        Вырезает http/https, t.me, HTML-ссылки и @username перед отправкой в чат
                                    </FormDescription>
                                </div>
                                <FormControl>
                                    <Switch
                                        checked={field.value}
                                        onCheckedChange={field.onChange}
                                        disabled={disabled || dropMediaCaptions}
                                    />
                                </FormControl>
                            </FormItem>
                        )}
                    />
                </>
            )}

            <div className="grid grid-cols-2 gap-3">
                <FormField
                    control={control}
                    name="delayMinSeconds"
                    render={({field}) => (
                        <FormItem>
                            <FormLabel>Мин. задержка (сек)</FormLabel>
                            <FormControl>
                                <Input
                                    type="number"
                                    min={0}
                                    {...field}
                                    disabled={disabled}
                                />
                            </FormControl>
                            <FormMessage/>
                        </FormItem>
                    )}
                />

                <FormField
                    control={control}
                    name="delayMaxSeconds"
                    render={({field}) => (
                        <FormItem>
                            <FormLabel>Макс. задержка (сек)</FormLabel>
                            <FormControl>
                                <Input
                                    type="number"
                                    min={0}
                                    {...field}
                                    disabled={disabled}
                                />
                            </FormControl>
                            <FormMessage/>
                        </FormItem>
                    )}
                />
            </div>

            <FormField
                control={control}
                name="repostEveryNth"
                render={({field}) => (
                    <FormItem>
                        <FormLabel>Каждое N-е сообщение</FormLabel>
                        <FormControl>
                            <Input
                                type="number"
                                min={1}
                                {...field}
                                disabled={disabled}
                            />
                        </FormControl>
                        <FormDescription>
                            1 = каждое сообщение, 2 = каждое второе и т.д.
                        </FormDescription>
                        <FormMessage/>
                    </FormItem>
                )}
            />

            <FormField
                control={control}
                name="skipProbability"
                render={({field}) => (
                    <FormItem>
                        <FormLabel>Вероятность пропуска (%)</FormLabel>
                        <FormControl>
                            <Input
                                type="number"
                                min={0}
                                max={100}
                                {...field}
                                disabled={disabled}
                            />
                        </FormControl>
                        <FormDescription>
                            0 = не пропускать, 50 = пропускать половину
                        </FormDescription>
                        <FormMessage/>
                    </FormItem>
                )}
            />

            <FormField
                control={control}
                name="maxRepostsPerDay"
                render={({field}) => (
                    <FormItem>
                        <FormLabel>Макс. отправок в день</FormLabel>
                        <FormControl>
                            <Input
                                type="number"
                                min={1}
                                placeholder="Без лимита"
                                value={field.value ?? ""}
                                onChange={(e) => {
                                    const val = e.target.value;
                                    field.onChange(val === "" ? null : Number(val));
                                }}
                                disabled={disabled}
                            />
                        </FormControl>
                        <FormDescription>
                            Оставьте пустым для снятия лимита
                        </FormDescription>
                        <FormMessage/>
                    </FormItem>
                )}
            />
        </>
    );
}
