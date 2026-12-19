import {useState} from "react";
import {Loader2, Plus, Sparkles} from "lucide-react";
import {Button} from "@/components/ui/button";
import {Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle, DialogTrigger} from "@/components/ui/dialog";
import {Textarea} from "@/components/ui/textarea";
import {Input} from "@/components/ui/input";
import {toast} from "sonner";
import {usePostApiV1Message, usePostApiV1MessageAiContent} from "@/api/endpoints/message/message.ts";
import {z} from "zod";
import {Controller, useForm} from "react-hook-form";
import {zodResolver} from "@hookform/resolvers/zod";
import {Form, FormControl, FormField, FormItem, FormLabel, FormMessage} from "@/components/ui/form";
import {localDateTimeToUtcIso, utcToLocalString} from "@/utils/convertLocalToIsoTime.tsx";
import {TimeSuggestions} from "@/components/message/time-suggestions.tsx";
import {MediaUploader} from "@/components/message/media-uploader.tsx";
import {CrossPostToggle} from "@/components/cross-post/cross-post-toggle.tsx";

const formSchema = z.object({
    scheduleId: z.string().min(1),
    timePosting: z.string({ required_error: "Выберите время публикации" }),
    textMessage: z.string().optional(),
    files: z.array(z.instanceof(File)),
    crossPostEnabled: z.boolean(),
    crossPostFormat: z.enum(["Inherit", "Teaser", "Full", "Announcement"])
});

type CreateMessageFormValues = z.infer<typeof formSchema>;

interface CreateMessageDialogProps {
    scheduleId: string;
    availableTimes?: string[] | null;
    onTimeSelect: (time: string) => void;
    onSuccess?: () => void;
    timeZone?: string | null;
}

export function CreateMessageDialog({ scheduleId, availableTimes, onTimeSelect, onSuccess, timeZone }: CreateMessageDialogProps) {
    const [open, setOpen] = useState(false);
    const [aiTopic, setAiTopic] = useState("");

    const form = useForm<CreateMessageFormValues>({
        resolver: zodResolver(formSchema),
        defaultValues: {
            scheduleId: scheduleId,
            textMessage: "",
            timePosting: "",
            files: [],
            crossPostEnabled: true,
            crossPostFormat: "Inherit"
        }
    });

    const generateAiContent = usePostApiV1MessageAiContent({
        mutation: {
            onSuccess: (data) => {
                if (data?.content) {
                    form.setValue('textMessage', data.content, { shouldValidate: true, shouldDirty: true });
                    toast.success("Текст сгенерирован");
                } else {
                    toast.warning("AI не вернул контент");
                }
            },
            onError: (error) => {
                toast.error("Ошибка генерации", { description: error.title || "Не удалось сгенерировать текст" });
            },
        },
    });

    const createMessage = usePostApiV1Message({
        mutation: {
            onSuccess: () => {
                toast.success("Успешно", { description: "Сообщение поставлено в очередь" });
                setOpen(false);
                setAiTopic("");
                form.reset();
                onSuccess?.();
            },
            onError: (error) => {
                toast.error("Ошибка", { description: error.title || "Не удалось создать сообщение" });
            },
        },
    });

    const onSubmit = (values: CreateMessageFormValues) => {
        const utcTimeForServer = localDateTimeToUtcIso(values.timePosting, timeZone);
        createMessage.mutate({
            data: {
                ScheduleId: values.scheduleId,
                TimePosting: utcTimeForServer,
                TextMessage: values.textMessage || undefined,
                Files: values.files.length > 0 ? values.files : undefined,
                CrossPostEnabled: values.crossPostEnabled,
                CrossPostFormat: values.crossPostFormat,
            },
        });
    };

    const handleTimeSuggestionClick = (time: string) => {
        form.setValue('timePosting', utcToLocalString(time, timeZone), { shouldValidate: true, shouldDirty: true });
        onTimeSelect(time);
    };

    const handleFilesAdded = (newFiles: File[]) => {
        const currentFiles = form.getValues('files');
        form.setValue('files', [...currentFiles, ...newFiles], { shouldValidate: true });
    };

    const handleFileRemove = (index: number) => {
        const currentFiles = form.getValues('files');
        form.setValue('files', currentFiles.filter((_, i) => i !== index));
    };

    const handleGenerateAi = () => {
        const currentText = form.getValues('textMessage')?.trim();
        const currentFiles = form.getValues('files');
        generateAiContent.mutate({
            data: {
                ScheduleId: scheduleId,
                TextMessage: currentText || undefined,
                Topic: aiTopic.trim() || undefined,
                Files: currentFiles.length > 0 ? currentFiles : undefined,
            },
        });
    };

    const currentTextValue = form.watch('textMessage')?.trim() ?? "";

    return (
        <Dialog open={open} onOpenChange={setOpen}>
            <DialogTrigger asChild>
                <Button>
                    <Plus className="h-4 w-4 mr-2" />
                    Создать сообщение
                </Button>
            </DialogTrigger>

            <DialogContent className="max-w-2xl sm:max-h-[90vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>Создание нового сообщения</DialogTitle>
                </DialogHeader>

                <Form {...form}>
                    <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-6 py-2">

                        <div className="space-y-2">
                            <div className="flex flex-col sm:flex-row gap-2">
                                <Input
                                    placeholder="Тема поста или подсказка для AI (необязательно)"
                                    value={aiTopic}
                                    onChange={(e) => setAiTopic(e.target.value)}
                                    disabled={generateAiContent.isPending}
                                />
                                <Button
                                    type="button"
                                    variant="outline"
                                    className="gap-1.5 shrink-0 border-violet-200 hover:bg-violet-50 text-violet-700"
                                    onClick={handleGenerateAi}
                                    disabled={generateAiContent.isPending}
                                >
                                    {generateAiContent.isPending ? (
                                        <Loader2 className="h-4 w-4 animate-spin" />
                                    ) : (
                                        <Sparkles className="h-4 w-4" />
                                    )}
                                    {generateAiContent.isPending
                                        ? "Генерация..."
                                        : currentTextValue
                                            ? "AI: переписать"
                                            : "AI: сгенерировать"}
                                </Button>
                            </div>

                            <FormField
                                control={form.control}
                                name="textMessage"
                                render={({ field }) => (
                                    <FormItem>
                                        <FormLabel>Текст сообщения</FormLabel>
                                        <FormControl>
                                            <Textarea
                                                placeholder="Введите текст поста..."
                                                className="resize-y min-h-[120px]"
                                                {...field}
                                            />
                                        </FormControl>
                                        <FormMessage />
                                    </FormItem>
                                )}
                            />
                        </div>

                        <Controller
                            control={form.control}
                            name="crossPostEnabled"
                            render={({field}) => (
                                <CrossPostToggle
                                    id="create-cross-post"
                                    enabled={field.value}
                                    onEnabledChange={field.onChange}
                                    format={form.watch("crossPostFormat")}
                                    onFormatChange={(value) => form.setValue("crossPostFormat", value, {shouldDirty: true})}
                                    disabled={createMessage.isPending}
                                />
                            )}
                        />

                        <div className="space-y-3">
                            <FormField
                                control={form.control}
                                name="timePosting"
                                render={({ field }) => (
                                    <FormItem className="flex flex-col">
                                        <FormLabel>Время публикации</FormLabel>
                                        <FormControl>
                                            <Input
                                                id="time-create"
                                                type="datetime-local"
                                                {...field}
                                                className="w-[240px]"
                                            />
                                        </FormControl>
                                        <FormMessage />
                                    </FormItem>
                                )}
                            />

                            <TimeSuggestions
                                availableTimes={availableTimes}
                                onSelect={handleTimeSuggestionClick}
                                timeZone={timeZone}
                            />
                        </div>

                        <MediaUploader
                            files={form.watch('files')}
                            onFilesAdded={handleFilesAdded}
                            onFileRemove={handleFileRemove}
                            disabled={createMessage.isPending}
                        />

                        <DialogFooter>
                            <Button type="button" variant="outline" onClick={() => setOpen(false)}>
                                Отмена
                            </Button>
                            <Button type="submit" disabled={createMessage.isPending}>
                                {createMessage.isPending ? (
                                    <>
                                        <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                                        Создание...
                                    </>
                                ) : (
                                    "Создать"
                                )}
                            </Button>
                        </DialogFooter>
                    </form>
                </Form>
            </DialogContent>
        </Dialog>
    );
}